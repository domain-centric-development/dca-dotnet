using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Conditions;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.In;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace DomainCentric.ArchRules.Rules;

/// <summary>
/// Hexagonal Architecture (Ports and Adapters) rules: separation between ports and adapters,
/// incoming adapters drive the application through its input ports, outgoing adapters implement
/// outbound ports, adapters never talk to each other directly, incoming adapters stay inside their
/// own bounded context and obtain no domain collaborator of their own, and outgoing adapters never
/// drive the application.
/// </summary>
public sealed class HexagonalRules : IDcaRuleSet
{
    /// <summary>Java rules of this set that have no .NET reading (none).</summary>
    public static readonly IReadOnlyDictionary<string, DcaRules.NotApplicableRule> NotApplicable = new Dictionary<string, DcaRules.NotApplicableRule>();

    public HexagonalRules(DcaLayout layout)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        Rules = new List<IDcaRule>
        {
            DomainMustNotAccessAdapters(),
            ApplicationMustNotAccessAdapters(),
            ControllersMustNotAccessRepositories(),
            IncomingAdaptersMustNotUseInfrastructureImplementations(),
            OutgoingAdaptersMustNotUseInfrastructureImplementations(),
            AdaptersMustNotCommunicateDirectly(),
            IncomingAdaptersStayInOwnContext(),
            RepositoryClassesResideInOutgoingAdapter(),
            SharedOutputPortsExtendOutputPort(),
            OutputPortsMustNotResideInDomain(),
            IncomingAdaptersMustDependOnInputPortsNotUseCaseClasses(),
            IncomingAdaptersMustNotDependOnDomainServices(),
            OutgoingAdaptersMustNotDependOnInputPorts(),
            GetHandlersMustNotDriveCommands(),
            AdaptersPublishNoEnumMemberName(),
            ListenersThatDriveAnInputPortRunAfterTheCommit(),
            ControllersResideInIncomingAdapters(),
            OutputPortImplementationsResideInOutgoingAdapters(),
            ClaimsOnlyAuthorizationIsDeclaredOnTheRoute(),
            OutgoingAdaptersDoNotChangeAggregates(),
            OutputPortsServeOneConcept(),
            OutputPortsCarryNoMediumType(),
        }.AsReadOnly();
    }

    public string Name => "hexagonal";

    public IReadOnlyList<IDcaRule> Rules { get; }

    /// <summary>The layout this rule set was built for.</summary>
    public DcaLayout Layout { get; }

    /// <summary>Pattern of event consumers - the incoming adapters that react to other modules' integration events; every segment comes from the layout.</summary>
    private string EventConsumerPattern() => Layout.IncomingEventAdapterPattern;

    /// <summary>Regular expression matching any of the given namespace patterns.</summary>
    internal static string AnyOf(IEnumerable<string> patterns) => DcaLayout.AnyOf(patterns);

    /// <summary>
    /// Whether a class is a controller: it derives from the configured controller/page-model base, carries
    /// the API-controller attribute, or its name ends with <c>Controller</c> or the layout's controller suffix.
    /// </summary>
    internal static bool IsController(Class type, DcaLayout layout) =>
        type.Name.EndsWith(layout.ControllerSuffix, StringComparison.Ordinal)
        || type.Name.EndsWith(layout.RestControllerSuffix, StringComparison.Ordinal)
        || (FrameworkTypes.IsSet(layout.FrameworkTypes.ControllerBase) && type.IsAssignableTo(layout.FrameworkTypes.ControllerBase))
        || (FrameworkTypes.IsSet(layout.FrameworkTypes.PageModelBase) && type.IsAssignableTo(layout.FrameworkTypes.PageModelBase))
        || (FrameworkTypes.IsSet(layout.FrameworkTypes.ApiControllerAttribute)
            && type.Attributes.Any(a => a.FullName == layout.FrameworkTypes.ApiControllerAttribute));

    public IDcaRule DomainMustNotAccessAdapters() =>
        DcaRule.Of(
            "DCA-HEX-001",
            "Classes from the domain should not access port adapters",
            "Domain should not depend on adapters (ports and adapters pattern)",
            arch => Types().That().FollowCustomPredicate(arch.InDomainModel, "are in the domain model")
                .Should().NotDependOnAnyTypesThat().FollowCustomPredicate(arch.InAdapter, "are in an adapter"))
        .Selecting(
            "Types in <module>.Domain.Model of every module root - the domain model"
                + " namespace, not the whole domain layer.")
        .Checking(
            "No dependency on a type in <module>.Adapter of any module root, incoming or"
                + " outgoing. Domain types outside the model namespace (domain services, events) are"
                + " not selected. An empty selection passes.");

    public IDcaRule ApplicationMustNotAccessAdapters() =>
        DcaRule.Of(
            "DCA-HEX-002",
            "Application Services should not access port adapters",
            "Application services should only depend on domain and outbound ports, not adapters",
            arch => Types().That().FollowCustomPredicate(arch.InApplication, "are in the application layer")
                .Should().NotDependOnAnyTypesThat().FollowCustomPredicate(arch.InAdapter, "are in an adapter"))
        .Selecting(
            "Types in <module>.Application of every module root, Application.Shared"
                + " included.")
        .Checking(
            "No dependency on a type in <module>.Adapter of any module root. An empty"
                + " selection passes.");

    public IDcaRule ControllersMustNotAccessRepositories() =>
        DcaRule.Of(
            "DCA-HEX-003",
            "Controllers and Resources must never access repositories directly",
            "Controllers must go through use cases (input ports), never directly to repositories",
            arch => Classes().That().FollowCustomPredicate(c => IsController(c, Layout), "are controllers")
                .Should().NotDependOnAnyTypesThat()
                .FollowCustomPredicate(t => arch.Layout.Markers.Is(nameof(DcaMarkers.Repository), t), "are repositories"))
        .Selecting(
            "Controller classes anywhere in the loaded assemblies: a class whose name ends with"
                + " the configured controller suffix or the configured REST-controller suffix, one deriving"
                + " from the configured controller or page-model base class, or one carrying the"
                + " configured API-controller attribute. Not restricted to adapter namespaces.")
        .Checking(
            "No dependency on a type assignable to IRepository - the port interface or an"
                + " implementation. Other output ports (IStore, event publishers) are not checked; a"
                + " controller that reaches a repository through another class is not reported. An"
                + " empty selection passes.");

    public IDcaRule IncomingAdaptersMustNotUseInfrastructureImplementations() =>
        DcaRule.Of(
            "DCA-HEX-004",
            "Incoming Adapters must only use outbound ports (not infrastructure implementations)",
            "Incoming adapters should only use outbound ports declared as interfaces (Ports.Out), not"
                + " infrastructure implementation details",
            arch => Types().That().FollowCustomPredicate(arch.InIncomingAdapter, "are in the incoming adapters")
                .Should().NotDependOnAnyTypesThat()
                .FollowCustomPredicate(arch.IsInfrastructureImplementation, "are infrastructure implementations"))
        .Selecting(
            "Types in <module>.Adapter.Incoming of every module root.")
        .Checking(
            "No dependency on a type in an infrastructure namespace: the global"
                + " Root.Infrastructure or an isolated module's own <module>.Infrastructure, the"
                + " namespace itself or any sub-namespace with an exact segment boundary. The shared"
                + " kernel's infrastructure namespace does not count as an infrastructure"
                + " implementation. An empty selection passes.");

    public IDcaRule OutgoingAdaptersMustNotUseInfrastructureImplementations() =>
        DcaRule.Check("DCA-HEX-005", "Outgoing adapters must not use another module's infrastructure",
            "Technical infrastructure reuse preserves module isolation",
            arch => DcaRule.Fail("Another module's infrastructure is forbidden",
                arch.Types.Where(arch.InOutgoingAdapter)
                    .SelectMany(adapter => adapter.Dependencies.Select(d => d.Target)
                        .Where(target => arch.IsInfrastructureImplementation(target)
                            && arch.IsolatedModuleRoots().Any(root => root != arch.ModuleRootOf(adapter)
                                && DcaLayout.IsBelow(target.Namespace?.FullName ?? "", root + "." + Layout.InfrastructureSegment)))
                        .Select(target => $"{adapter.FullName} depends on {target.FullName}")).ToList()))
        .Selecting("Types in every module's outgoing adapter namespace.")
        .Checking("Global and own-module infrastructure dependencies pass; another module's infrastructure fails. Boundaries use exact namespace segments.");

    public IDcaRule AdaptersMustNotCommunicateDirectly() =>
        DcaRule.Of(
            "DCA-HEX-006",
            "Incoming port adapters must not depend directly on outgoing port adapters"
                + " within the same context",
            "Port adapters should communicate through application services, not directly (event"
                + " consumers are the exception)",
            arch => Types().That().FollowCustomPredicate(arch.InIncomingAdapter, "are in the incoming adapters")
                .And().DoNotResideInNamespaceMatching(EventConsumerPattern())
                .Should().NotDependOnAnyTypesThat().FollowCustomPredicate(arch.InOutgoingAdapter, "are in the outgoing adapters"))
        .Selecting(
            "Types in <module>.Adapter.Incoming of every module root, excluding those"
                + " below the configured event-consumer segment (Adapter.Incoming.Event by default).")
        .Checking(
            "No dependency on a type in <module>.Adapter.Outgoing of any module root. The"
                + " reverse direction (an outgoing adapter using an incoming one) and dependencies"
                + " between two incoming or two outgoing adapters are not checked. An empty"
                + " selection passes.");

    /// <summary>
    /// DCA-HEX-007. Structural, over every module that owns a DCA layer (<see cref="DcaArchitecture.IsolatedModuleRoots"/>),
    /// declared as a bounded context or not — so an undeclared module can neither reach out nor be reached into.
    /// </summary>
    public IDcaRule IncomingAdaptersStayInOwnContext()
    {
        const string title = "Incoming adapters depend on no other module, except event consumers on the events"
            + " they subscribe to";
        const string rationale = "An incoming adapter drives its own module only: a controller that needs a sibling's"
            + " data goes through its own use case, output port and outgoing adapter to the sibling's published api"
            + " - only a subscription legitimately meets a foreign contract on the incoming side";
        return DcaRule.Check(
            "DCA-HEX-007",
            title,
            rationale,
            arch =>
            {
                var perModule = new List<IArchRule>();
                foreach (var module in arch.IsolatedModuleRoots())
                {
                    var otherModules = arch.ModuleRootPatternsExcluding(module);
                    if (otherModules.Length == 0)
                    {
                        continue;
                    }

                    perModule.Add(
                        Types().That().FollowCustomPredicate(arch.InLayerOf(DcaLayout.Layer.IncomingAdapter, module), "are in the incoming adapters of " + module)
                            .And().DoNotResideInNamespaceMatching(EventConsumerPattern())
                            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(AnyOf(otherModules))
                            .Because("Incoming adapters in module '" + arch.ContextName(module)
                                + "' drive their own module only - reach a sibling through an own use case, output port and outgoing adapter"));
                }

                DcaRule.EvaluateAll(perModule, arch, title, rationale);
            })
            .Selecting(
                "Per isolated module root - every module root except the shared kernel, declared"
                + " a bounded context or not: types in <module>.Adapter.Incoming, excluding"
                + " those below the configured event-consumer segment (Adapter.Incoming.Event by"
                + " default), which are the exemption. A module that is the only isolated module is skipped.")
            .Checking(
                "No dependency on any type in another isolated module root (<other> and below), its"
                + " published Api and Events namespaces included - the allow-list DCA-STR-006 grants"
                + " outgoing adapters does not apply on the incoming side. Event consumers are not"
                + " selected and so may depend on the events they subscribe to. Dependencies on the"
                + " shared kernel and on namespaces outside every module root are not checked."
                + " Findings of all modules are collected and reported together; a module without"
                + " incoming adapters passes.");
    }

    public IDcaRule RepositoryClassesResideInOutgoingAdapter() =>
        DcaRule.Of(
            "DCA-HEX-008",
            "Classes named *Repository must reside in the outgoing adapter namespace (name-based discovery of unmarked repositories)",
            "Repository implementations are secondary adapters (outgoing ports)",
            arch => Classes().That().HaveNameEndingWith("Repository")
                .Should().FollowCustomCondition(LayerConditions.PlacedIn(arch.InOutgoingAdapter, "the outgoing adapters"), "be in the outgoing adapters"))
        .Selecting(
            "Classes anywhere in the loaded assemblies whose name ends with Repository -"
                + " implementations and abstract base classes alike. The IRepository port interfaces"
                + " themselves are not selected.")
        .Checking(
            "Each resides in <module>.Adapter.Outgoing of some module root. Whether the"
                + " class implements an IRepository port is not checked - only the name is. An empty"
                + " selection passes.");

    public IDcaRule SharedOutputPortsExtendOutputPort() =>
        DcaRule.Of(
            "DCA-HEX-009",
            "Output Ports in Application.Shared must extend IOutputPort",
            "Top-level interfaces in Application.Shared are output ports and must extend IOutputPort to"
                + " be part of the port hierarchy. Nested interfaces (e.g. IIdentityProvider.Identity)"
                + " are part of their enclosing port's contract, not ports themselves",
            arch => Interfaces().That().FollowCustomPredicate(arch.InSharedOutputPorts, "are shared output ports")
                .And().FollowCustomPredicate(i => !i.IsNested, "are top-level interfaces")
                .Should().FollowCustomCondition(
                    i => new ConditionResult(i, arch.Layout.Markers.Is(nameof(DcaMarkers.OutputPort), i), $"is not assignable to {arch.Layout.Markers.OutputPort}"),
                    "be assignable to the configured output-port marker"))
        .Selecting(
            "Top-level interfaces in <module>.Application.Shared of every module root."
                + " Nested interfaces are not selected - they belong to their enclosing port's"
                + " contract.")
        .Checking(
            "The interface is assignable to IOutputPort, directly or through IRepository,"
                + " IStore, IDomainEventPublisher, IIntegrationEventPublisher or another IOutputPort"
                + " sub-interface. Classes, records and enums in Application.Shared are not checked."
                + " An empty selection passes. The rule presumes the vocabulary has a common port"
                + " root: OutputPort must be set whenever any port role is, because every port of"
                + " the project is measured against it. A vocabulary that has no such root has"
                + " nothing this rule can assert - switch the id off rather than pointing the role"
                + " at an unrelated type.");

    public IDcaRule OutputPortsMustNotResideInDomain() =>
        DcaRule.Of(
            "DCA-HEX-010",
            "Output ports must not reside in the domain layer",
            "output ports (IRepository, IStore, IOutputPort) are an application-layer concern and must live"
                + " in Application/Shared/, not Domain/",
            arch => Interfaces().That().FollowCustomPredicate(i => arch.Layout.Markers.Is(nameof(DcaMarkers.OutputPort), i), "are output ports")
                .Should().FollowCustomCondition(
                    i => new ConditionResult(i, !arch.InDomain(i), "is in the domain layer"), "not be in the domain layer"))
        .Selecting(
            "Interfaces anywhere in the loaded assemblies that are assignable to"
                + " IOutputPort - the building-block port interfaces themselves included.")
        .Checking(
            "None resides in <module>.Domain of any module root. Classes implementing an"
                + " output port are not selected; where an interface outside the domain has to live"
                + " is not checked here. An empty selection passes.");

    public IDcaRule IncomingAdaptersMustDependOnInputPortsNotUseCaseClasses() =>
        DcaRule.Of(
            "DCA-HEX-011",
            "Incoming Adapters must depend on input port interfaces, not on use case classes",
            "A driving adapter drives the application through its port. Injecting the concrete"
                + " implementation instead couples the adapter to one realisation of the use case,"
                + " defeats the Dependency Inversion Principle the port exists for, and makes the"
                + " adapter untestable without the real use case and everything it depends on",
            arch => SelectionArchRule.ForEach(
                "classes in incoming adapters should not depend on a use case class",
                () => arch.Classes.Where(arch.InIncomingAdapter),
                c => c.Dependencies
                    .Select(d => d.Target)
                    .Where(t => IsUseCaseImplementation(arch, t))
                    .Select(t => $"{c.FullName} depends on the use case class {t.FullName}")
                    .OrderBy(v => v, StringComparer.Ordinal)))
        .Selecting(
            "Classes in <module>.Adapter.Incoming of every module root, event consumers"
                + " included.")
        .Checking(
            "No dependency on a use case implementation: a class assignable to"
                + " IInputPort, directly or through an I*InputPort interface - abstract base classes"
                + " included. Depending on the input port interfaces themselves is what the rule"
                + " expects. An empty selection passes.",
            "inject the I<UseCaseName>InputPort interface instead of the <UseCaseName> class");

    /// <summary>
    /// DCA-HEX-012. Selects every class in an incoming adapter namespace (event consumers included) and reports each
    /// dependency on a type assignable to <see cref="IDomainService"/> — a field, constructor parameter, member type
    /// or call. Constructor parameters are read from the runtime type as well, because ArchUnitNET attributes the
    /// body of an async member to its state machine. Outgoing adapters are outside the selection.
    /// </summary>
    public IDcaRule IncomingAdaptersMustNotDependOnDomainServices() =>
        DcaRule.Of(
            "DCA-HEX-012",
            "Incoming Adapters must not depend on domain services",
            "An incoming adapter translates external input, calls an input port and formats its result."
                + " Injecting or invoking a domain service bypasses the application boundary; the use case owns"
                + " that collaboration and puts its outcome into the result. Outgoing adapters are outside this"
                + " rule - repositories and other driven adapters may construct or reconstitute domain objects"
                + " while implementing output ports",
            arch => SelectionArchRule.ForEach(
                "classes in incoming adapters should not depend on a domain service",
                () => arch.Classes.Where(arch.InIncomingAdapter),
                adapter =>
                {
                    var services = adapter.Dependencies
                        .Select(d => d.Target)
                        .Where(t => !t.IsGenericParameter && IsRole(arch, t, nameof(DcaMarkers.DomainService)))
                        .Select(t => t.FullName);
                    var runtime = arch.RuntimeType(adapter);
                    if (runtime is not null)
                    {
                        services = services.Concat(runtime
                            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                            .SelectMany(c => c.GetParameters())
                            .Select(p => p.ParameterType)
                            .Where(t => arch.Layout.Markers.Is(nameof(DcaMarkers.DomainService), t))
                            .Select(t => t.FullName!));
                    }

                    return services.Distinct()
                        .Select(s => $"{adapter.FullName} depends on the domain service {s}")
                        .OrderBy(v => v, StringComparer.Ordinal);
                }))
        .Selecting(
            "Classes in <module>.Adapter.Incoming of every module root, event consumers"
                + " included. Outgoing adapters are not selected.")
        .Checking(
            "No dependency on a type assignable to IDomainService - the building-block marker"
                + " interface, any sub-interface of it and every class implementing one. A domain"
                + " class without the marker is not a domain service by this rule. Injecting it,"
                + " calling it or naming it in a signature all count as a dependency; constructor"
                + " parameters are read from the runtime type as well, so a service injected into an"
                + " adapter whose members are all async is still found. An empty selection passes.",
            "move the collaboration into the use case and carry its outcome in the result; DCA-ADV-021 holds"
                + " the same for every caller outside the application");

    /// <summary>
    /// DCA-HEX-013. The direction of an adapter is decided by who calls whom: an adapter that invokes an input port
    /// drives the application and is incoming, whatever namespace it sits in. Constructor parameters are read from
    /// the runtime type as well, because ArchUnitNET attributes the body of an async member to its state machine.
    /// </summary>
    public IDcaRule OutgoingAdaptersMustNotDependOnInputPorts() =>
        DcaRule.Of(
            "DCA-HEX-013",
            "Outgoing Adapters must not depend on input ports",
            "An outgoing adapter is driven: the application calls it through an output port. One that"
                + " calls an input port drives the application instead - it is an incoming adapter"
                + " filed on the wrong side, and the call it makes runs a second use case from inside"
                + " the first one's outgoing edge",
            arch => SelectionArchRule.ForEach(
                "classes in outgoing adapters should not depend on an input port",
                () => arch.Classes.Where(arch.InOutgoingAdapter),
                adapter =>
                {
                    var ports = adapter.Dependencies
                        .Select(d => d.Target)
                        .Where(t => !t.IsGenericParameter && IsRole(arch, t, nameof(DcaMarkers.InputPort)))
                        .Select(t => t.FullName);
                    var runtime = arch.RuntimeType(adapter);
                    if (runtime is not null)
                    {
                        ports = ports.Concat(runtime
                            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                            .SelectMany(c => c.GetParameters())
                            .Select(p => p.ParameterType)
                            .Where(t => arch.Layout.Markers.Is(nameof(DcaMarkers.InputPort), t))
                            .Select(t => t.FullName!));
                    }

                    return ports.Distinct()
                        .Select(p => $"{adapter.FullName} depends on the input port {p}")
                        .OrderBy(v => v, StringComparer.Ordinal);
                }))
        .Selecting("Classes in <module>.Adapter.Outgoing of every module root.")
        .Checking(
            "No dependency on a type assignable to IInputPort - the input port interfaces and the use"
                + " case classes implementing them, of any module. Calling another module's published"
                + " api is not a dependency on an input port, even where that api delegates to one"
                + " - only direct dependencies are read; constructor parameters are read from the"
                + " runtime type as well, so a port injected into an adapter whose members are all"
                + " async is still found. An empty selection passes.",
            "move the class to the incoming adapter namespace, or let the use case reach the"
                + " capability through an output port");

    /// <summary>
    /// DCA-HEX-014 (experimental). A state-changing use case is reached only by an unsafe method. Handlers are found
    /// through the GET-mapping roles of the framework preset; the call is followed through the class's own helpers.
    /// </summary>
    public IDcaRule GetHandlersMustNotDriveCommands() =>
        DcaRule.Of(
            "DCA-HEX-014",
            "GET handlers must not drive an input port that takes a command",
            "A state-changing use case is reached only by an unsafe HTTP method, never by GET; links do not"
                + " create state. Prefetching, crawlers and cross-site navigation follow a link without asking,"
                + " and would otherwise trigger the change. A handler that names no HTTP method answers GET as well",
            arch => SelectionArchRule.ForEach(
                "GET handlers in incoming adapters should not drive an input port that takes a command",
                () => arch.Classes.Where(c => !c.IsCompilerGenerated && arch.InIncomingAdapter(c)),
                adapter =>
                {
                    var roles = arch.Layout.FrameworkTypes;
                    var violations = new List<string>();
                    var runtime = arch.RuntimeType(adapter);
                    if (runtime is null)
                    {
                        return violations;
                    }

                    var byPrefix = IsController(adapter, arch.Layout);
                    var routesActions = byPrefix && !(FrameworkTypes.IsSet(roles.PageModelBase) && adapter.IsAssignableTo(roles.PageModelBase));
                    var graph = new IntraClassCalls(runtime);
                    foreach (var handler in graph.Units.OfType<MethodInfo>()
                        .Where(m => m.DeclaringType == runtime && IsGetHandler(m, roles, byPrefix, routesActions)))
                    {
                        foreach (var call in graph.ReachableFrom(handler).SelectMany(IntraClassCalls.IlCalls))
                        {
                            var command = CommandTakenBy(call, arch.Layout.Markers);
                            if (command is not null)
                            {
                                violations.Add($"{adapter.FullName}.{handler.Name} handles GET and drives"
                                    + $" {call.DeclaringType!.Name.Split('`')[0]}.{call.Name} with the command {command}");
                            }
                        }
                    }

                    return violations;
                }))
        .Experimental()
        .Selecting(
            "Methods declared by classes in <module>.Adapter.Incoming of every module root that carry an"
                + " attribute of the configured GET-mapping role (derived attributes included) - for an entry"
                + " that names a property value, an attribute of that type whose property holds the value (a"
                + " general verb attribute restricted to GET); for an entry that names a property without a value,"
                + " a public instance method of a class recognised as a controller, not a page model, that"
                + " carries no attribute of the configured non-action role and none of whose attributes of that"
                + " type holds a value (an action that names no HTTP method) - or - on a"
                + " class recognised as a controller or page model - whose name starts with a configured"
                + " GET-handler prefix. A mapping that names no HTTP method answers every method, GET included,"
                + " and counts as a GET handler. Both roles are empty in the None() preset, which then selects"
                + " nothing.")
        .Checking(
            "No method reached from the handler through calls within the class - async state machines and"
                + " lambdas included - calls a method of a type assignable to IInputPort that takes a"
                + " command (the configured command role, by default a simple name ending with Command) as a"
                + " parameter. A mapping that names no HTTP method is checked like"
                + " a GET handler. A handler mapped by a routing call rather than"
                + " by an attribute or a name is not seen, and a command reached through a second class is"
                + " not followed. An empty selection passes.",
            "map the handler to POST, PUT or DELETE, or let the GET handler ask a query");

    /// <summary>
    /// DCA-HEX-017 (experimental). A reaction to an event drives a use case after the publishing transaction
    /// committed, in a transaction of its own. Listeners are found through the event-listener types of the
    /// framework preset; the call is followed through the class's own helpers.
    /// </summary>
    public IDcaRule ListenersThatDriveAnInputPortRunAfterTheCommit() =>
        DcaRule.Of(
            "DCA-HEX-017",
            "Event listeners that drive an input port must run after the commit in their own transaction",
            "A reaction to an event changes state or performs an external effect through a use case. Run inside"
                + " the transaction that raised the event, it changes a second aggregate in the first one's"
                + " transaction, a failure in the reaction rolls back the fact that caused it, and a retry of the"
                + " request runs the reaction again. A listener that only translates or measures calls output ports"
                + " and may run in that transaction",
            arch =>
            {
                var roles = arch.Layout.FrameworkTypes;
                return SelectionArchRule.ForEach(
                    "event listeners that run in the raising transaction should not drive an input port",
                    () => roles.EventListenerTypes.Count > 0 && roles.TransactionalEventListenerTypes.Count > 0
                        ? arch.Classes.Where(c => !c.IsCompilerGenerated
                            && roles.EventListenerTypes.Any(t => c.IsAssignableTo(t))
                            && !roles.TransactionalEventListenerTypes.Any(t => c.IsAssignableTo(t)))
                        : [],
                    listener =>
                    {
                        var runtime = arch.RuntimeType(listener);
                        if (runtime is null)
                        {
                            return [];
                        }

                        var ports = new IntraClassCalls(runtime).Units
                            .SelectMany(IntraClassCalls.IlCalls)
                            .Where(call => call.DeclaringType is not null && arch.Layout.Markers.Is(nameof(DcaMarkers.InputPort), call.DeclaringType))
                            .Select(call => $"{call.DeclaringType!.Name.Split('`')[0]}.{call.Name}")
                            .Distinct()
                            .OrderBy(name => name, StringComparer.Ordinal)
                            .ToList();
                        return ports.Count > 0
                            ? [$"{listener.FullName} drives {string.Join(", ", ports)} inside the transaction that raised the event"]
                            : (IEnumerable<string>)[];
                    });
            })
        .Experimental()
        .Selecting(
            "Classes of every module root assignable to a type of the configured event-listener role and to none"
                + " of the configured transactional-event-listener role. With either role empty - both are empty in"
                + " every preset - nothing is selected and the rule passes.")
        .Checking(
            "No method of such a class - async state machines and lambdas included - calls a method of a type"
                + " assignable to IInputPort. The rule reads the listener's kind, not whether an outbox backs it; an"
                + " input port reached through a second class is not followed. An empty selection passes.",
            "deliver the reaction after the commit in its own transaction - a transactional listener backed"
                + " by an outbox - or let the listener call only output ports");

    /// <summary>
    /// DCA-HEX-018 (experimental). A controller is an incoming adapter: it lives where the incoming adapters live, or
    /// every rule that selects incoming adapters passes it by. Controllers are found through the framework types, not
    /// by name.
    /// </summary>
    public IDcaRule ControllersResideInIncomingAdapters() =>
        DcaRule.Of(
            "DCA-HEX-018",
            "Controllers must reside in an incoming adapter package",
            "A controller turns a request into a command or a query and is an incoming adapter. Outside the incoming"
                + " adapter packages it is outside the selection of every rule written for incoming adapters - the"
                + " GET-handler rule, the controller naming rules, the boundary rules - and passes them all",
            arch =>
            {
                var roles = arch.Layout.FrameworkTypes;
                return SelectionArchRule.ForEach(
                    "controllers should reside in an incoming adapter namespace",
                    () => arch.Classes
                        .Where(c => !c.IsCompilerGenerated && c.IsAbstract != true
                            && ((FrameworkTypes.IsSet(roles.ControllerBase) && c.IsAssignableTo(roles.ControllerBase))
                                || (FrameworkTypes.IsSet(roles.PageModelBase) && c.IsAssignableTo(roles.PageModelBase))
                                || (FrameworkTypes.IsSet(roles.ApiControllerAttribute) && c.Attributes.Any(a => a.FullName == roles.ApiControllerAttribute)))),
                    c => arch.InIncomingAdapter(c) ? [] : [$"{c.FullName} is a controller outside the incoming adapters"]);
            })
        .Experimental()
        .Selecting(
            "Non-abstract classes of the scan that derive from the configured controller or page-model base or carry"
                + " the configured API-controller attribute. A class is not selected for its name. In the None() preset"
                + " every role is empty and nothing is selected.")
        .Checking(
            "Each resides in <Module>.Adapter.Incoming of some module root. Where in the incoming adapters it sits -"
                + " which protocol segment - is not checked.",
            "move the controller into the incoming adapter namespace of its module");

    /// <summary>
    /// DCA-HEX-019 (experimental). Every implementation of an output port is an outgoing adapter - the implemented port
    /// says so - so the layout may place it in no other layer. The composition root wires an implementation to its port
    /// and holds none itself - except the bridge that hands a port a second use case: it implements an output port and
    /// drives an input port, so it is wiring. C# cannot implement an interface with a lambda, so here the bridge is
    /// always a small class. A class in no layer is <c>DCA-LAY-007</c>'s.
    /// </summary>
    public IDcaRule OutputPortImplementationsResideInOutgoingAdapters() =>
        DcaRule.Check(
            "DCA-HEX-019",
            "Output port implementations are placed in the outgoing adapters",
            "An output port is what the application needs from outside; whatever implements it is an outgoing"
                + " adapter - the implemented port says so. An implementation placed in the infrastructure namespace,"
                + " the application, the domain or in no layer at all is outside the selection of every rule written"
                + " for outgoing adapters, and infrastructure then holds behaviour instead of wiring alone",
            arch =>
            {
                var violations = new List<string>();
                foreach (var type in arch.Classes.Where(c => !c.IsCompilerGenerated && IsRole(arch, c, nameof(DcaMarkers.OutputPort))))
                {
                    var placement = arch.PlacementOf(type);
                    if (placement is null)
                    {
                        violations.Add($"{type.FullName} implements an output port but sits in no layer - declare the layer"
                            + " of its namespace (DCA-LAY-007 lists such types), or switch the hexagonal set off while the"
                            + " project has no layers");
                        continue;
                    }

                    if (placement.Layer == DcaLayout.Layer.OutgoingAdapter)
                    {
                        continue;
                    }

                    if (placement.Layer == DcaLayout.Layer.Infrastructure && DependsOnAnInputPort(arch, type))
                    {
                        continue;
                    }

                    violations.Add($"{type.FullName} implements an output port but is placed in the {DcaLayout.RoleOf(placement.Layer)}"
                        + $" layer ({placement.Source.ToString().ToLowerInvariant()} {placement.LayerNamespace})");
                }

                DcaRule.Fail(
                    "Output port implementations are placed in the outgoing adapters",
                    violations.OrderBy(v => v, StringComparer.Ordinal).ToList(),
                    "move the implementation into the outgoing adapter layer of its module; the configuration in infrastructure only wires it to its port");
            })
        .Experimental()
        .Selecting(
            "Classes of the scan assignable to IOutputPort - repositories, stores, event publishers and every other"
                + " output port alike, abstract base classes included; compiler-generated classes are not selected."
                + " Not selected: a class in"
                + " an infrastructure namespace that depends on a type assignable to IInputPort - the bridge that"
                + " hands an output port a second use case, which is wiring.")
        .Checking(
            "Each is placed in the outgoing adapter layer - by default <Module>.Adapter.Outgoing, or wherever the"
                + " layout's outgoing-adapter marker places it - by a layer attribute on the class, on its namespace or"
                + " its assembly, or by the namespace path; a class the layout places in no layer is reported as well."
                + " DCA-TAC-015 and DCA-TAC-020 hold repositories and"
                + " stores the same way in the tactical set.");

    /// <summary>Whether a class depends on an input port: by a member it references or a constructor parameter.</summary>
    private static bool DependsOnAnInputPort(DcaArchitecture arch, IType type)
    {
        if (type.Dependencies.Select(d => d.Target)
            .Any(t => !t.IsGenericParameter && IsRole(arch, t, nameof(DcaMarkers.InputPort))))
        {
            return true;
        }

        var runtime = arch.RuntimeType(type);
        return runtime is not null && runtime
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .SelectMany(c => c.GetParameters())
            .Any(p => arch.Layout.Markers.Is(nameof(DcaMarkers.InputPort), p.ParameterType));
    }

    /// <summary>
    /// DCA-HEX-016 (experimental, informational). A value an adapter publishes from an enum is spelled explicitly,
    /// never derived from the member's name. Read from the IL: a <c>ToString</c> on the enum (through
    /// <c>constrained.</c> or after <c>box</c>), a boxed enum passed into a string-building call, an interpolation
    /// hole of the enum type, and <c>Enum.GetName</c> instantiated over it.
    /// </summary>
    public IDcaRule AdaptersPublishNoEnumMemberName() =>
        DcaRule.Informational(
            "DCA-HEX-016",
            "Diagnostic: adapters that publish an enum by its member name",
            "A value an adapter publishes from an enum is spelled explicitly - a code per value on the enum or"
                + " a mapping in the adapter - never derived from the member's name: renaming a member is a"
                + " refactoring inside the code and must not change what a client reads",
            arch =>
            {
                bool InnerEnum(Type? type) =>
                    type is { IsEnum: true } && (arch.InLayer(type, DcaLayout.Layer.Domain) || arch.InLayer(type, DcaLayout.Layer.Application));

                var observed = new List<string>();
                foreach (var adapter in arch.Types.Where(arch.InAdapter).OrderBy(t => t.FullName, StringComparer.Ordinal))
                {
                    var runtime = arch.RuntimeType(adapter);
                    if (runtime is null || runtime.IsNested)
                    {
                        continue;
                    }

                    // A record's generated PrintMembers/ToString spells every member - not the adapter's choice.
                    foreach (var unit in new IntraClassCalls(runtime).Units.Where(u => !u.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)))
                    {
                        Type? pending = null;
                        foreach (var (code, operand) in IntraClassCalls.IlInstructions(unit))
                        {
                            if ((code == System.Reflection.Emit.OpCodes.Box || code == System.Reflection.Emit.OpCodes.Constrained) && operand is Type boxed)
                            {
                                pending = InnerEnum(boxed) ? boxed : null;
                                continue;
                            }

                            if (operand is not MethodBase call)
                            {
                                continue;
                            }

                            var how = EnumNameUse(call, pending, InnerEnum, out var spelled);
                            pending = null;
                            if (how is not null)
                            {
                                observed.Add($"{adapter.FullName}.{IntraClassCalls.DisplayName(unit)} {how} the enum {spelled!.FullName}");
                            }
                        }
                    }
                }

                return observed.Distinct().ToList();
            })
        .Experimental()
        .Selecting(
            "Non-nested types in <module>.Adapter of every module root, incoming and outgoing, with their"
                + " runtime type in the loaded assemblies, together with their nested, async state-machine and"
                + " closure types; enums declared in a domain or application namespace of any module root.")
        .Checking(
            "Informational diagnostic only: lists a method that turns such an enum into its member name as"
                + " the IL shows it - ToString in any overload, called through a constrained call or on the"
                + " boxed value; the boxed value passed straight into a string-building call (concatenation,"
                + " formatting, joining, appending); an interpolation hole of the enum type; Enum.GetName or"
                + " Enum.GetNames over it - and never fails. Compiler-generated methods, such as a record's generated"
                + " PrintMembers and ToString, are not read. A boxed value stored first and formatted later,"
                + " a serializer that writes names, and a name read through a generic helper are not seen;"
                + " whether the text reaches a client stays with review.");

    /// <summary>
    /// The names of the methods through which code asks whether the caller holds a role or an authority - a
    /// principal's <c>IsInRole</c>, a security expression's <c>HasRole</c>. Matched by name, ignoring case, on any
    /// declaring type, so the rule names no framework type. A member that only hands the roles over is no question.
    /// </summary>
    private static readonly Regex RoleQuestion = new("^(is(user)?inrole|has(any)?(role|authority))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// DCA-HEX-020 (experimental, informational). A check that reads nothing but the caller's roles or claims is
    /// declared on the route, with the framework's own authorization attribute - not decided by a branch in the
    /// adapter's code. Read from the IL: every call an incoming adapter makes, its async state machines and closures
    /// included.
    /// </summary>
    public IDcaRule ClaimsOnlyAuthorizationIsDeclaredOnTheRoute() =>
        DcaRule.Informational(
            "DCA-HEX-020",
            "Diagnostic: incoming adapters that read the caller's roles in their own code",
            "A check that reads nothing but the caller's roles or claims - is this caller staff? - is a property of"
                + " the exposure and is declared on the route, with the framework's authorization annotation, where a"
                + " reader of the route sees it and the framework answers an unauthenticated and an unauthorized"
                + " caller apart. A branch on the caller's roles inside the adapter's code hides the gate and renders"
                + " whatever status the branch writes. A check that needs the stored data - is this yours? - is not"
                + " claims-only and belongs to the use case",
            arch =>
            {
                var attributes = Layout.FrameworkTypes.AuthorizationAttributeTypes;
                if (attributes.Count == 0)
                {
                    return new List<string>();
                }

                var declare = string.Join(" or ", attributes.Select(a => "[" + a[(a.LastIndexOf('.') + 1)..].Replace("Attribute", "", StringComparison.Ordinal) + "]"));
                var observed = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var adapter in arch.Types.Where(arch.InIncomingAdapter))
                {
                    var runtime = arch.RuntimeType(adapter);
                    if (runtime is null || runtime.IsNested)
                    {
                        continue;
                    }

                    foreach (var unit in new IntraClassCalls(runtime).Units)
                    {
                        foreach (var (_, operand) in IntraClassCalls.IlInstructions(unit))
                        {
                            if (operand is MethodBase call && RoleQuestion.IsMatch(call.Name))
                            {
                                observed.Add(
                                    $"{adapter.FullName}.{IntraClassCalls.DisplayName(unit)} reads the caller's roles through"
                                    + $" {call.DeclaringType?.Name}.{call.Name}() - declare a claims-only check on the route with"
                                    + $" {declare}; a check that needs the stored data belongs to the use case");
                            }
                        }
                    }
                }

                return observed.ToList();
            })
        .Experimental()
        .Selecting(
            "Non-nested types in the incoming adapter layer of every module root - by default <Module>.Adapter.Incoming"
                + " - with their runtime type in the loaded assemblies, together with their nested, async state-machine"
                + " and closure types, and the calls their IL makes. Nothing is selected when the configured"
                + " authorization-attribute role is empty: without a declarative form there is nothing to advise.")
        .Checking(
            "Informational diagnostic only: lists every call of a method whose name asks whether the caller holds a"
                + " role or an authority - IsInRole, IsUserInRole, HasRole, HasAnyRole, HasAuthority, HasAnyAuthority,"
                + " compared ignoring case - on any declaring type, and never fails. A policy or role named in the"
                + " authorization attribute is metadata, not a call, and is not listed. A member that only hands the"
                + " roles over is not listed, so an adapter that issues a token or builds the caller's principal"
                + " passes; for the same reason a role compared by the adapter itself - a claim of the role type"
                + " searched with FindAll or HasClaim - is not seen, nor is a helper of the project's own - IsAdmin(),"
                + " IsStaff() - declared outside the incoming adapter.");

    /// <summary>
    /// DCA-HEX-021 (experimental). An aggregate's state changes through its own methods, and the application decides
    /// when one runs; an outgoing adapter stores and loads what the aggregate holds. Read from the IL of each outgoing
    /// adapter, its async state machines and closures included, and from the IL of the aggregate method it calls.
    /// </summary>
    public IDcaRule OutgoingAdaptersDoNotChangeAggregates() =>
        DcaRule.Check(
            "DCA-HEX-021",
            "Outgoing adapters must not call state-changing methods of aggregate roots",
            "An aggregate's state changes through its own methods, each with its guard and its event, and the"
                + " application decides when one runs. An outgoing adapter that calls one changes the aggregate on a"
                + " path no use case owns, outside the transaction the use case draws and without the events it"
                + " publishes. The adapter stores and loads what the aggregate holds",
            arch =>
            {
                var markers = arch.Layout.Markers;
                var vocabularyBase = markers.AggregateRoot.Contains('.')
                    ? markers.AggregateRoot[..markers.AggregateRoot.LastIndexOf('.')]
                    : "";
                var violations = new SortedSet<string>(StringComparer.Ordinal);
                var verdicts = new Dictionary<MethodBase, string?>();
                foreach (var adapter in arch.RuntimeTypes()
                    .Where(t => !t.IsNested && arch.InLayer(t, DcaLayout.Layer.OutgoingAdapter)))
                {
                    foreach (var unit in new IntraClassCalls(adapter).Units)
                    {
                        foreach (var target in IntraClassCalls.IlCalls(unit))
                        {
                            if (target.DeclaringType is not { } owner || !markers.Is(nameof(DcaMarkers.AggregateRoot), owner)
                                || owner.Namespace == vocabularyBase)
                            {
                                continue;
                            }

                            if (!verdicts.TryGetValue(target, out var change))
                            {
                                verdicts[target] = change = StateChangeOf(target);
                            }

                            if (change is not null)
                            {
                                violations.Add($"{adapter.FullName}.{IntraClassCalls.DisplayName(unit)} calls"
                                    + $" {owner.Name.Split('`')[0]}.{target.Name} - {change}");
                            }
                        }
                    }
                }

                DcaRule.Fail(
                    "Outgoing adapters must not call state-changing methods of aggregate roots",
                    violations.ToList(),
                    "let a use case load the aggregate, call the method and save it; the adapter only stores what the"
                    + " aggregate holds");
            })
        .Experimental()
        .Selecting(
            "Every non-nested type in the outgoing adapter layer of every module root - by default"
                + " <Module>.Adapter.Outgoing - with its runtime type in the loaded assemblies, together with its nested,"
                + " async state-machine and closure types, and the calls their IL makes. Nothing is selected when no type"
                + " carries the aggregate-root role.")
        .Checking(
            "No code unit calls a method of a type carrying the aggregate-root role that changes its state - a"
                + " non-static method that returns void, Task or ValueTask without a result, a property setter, or one"
                + " that sets a field of its own class; the called method is read where it is declared, methods"
                + " inherited from the root's base classes included. An init accessor runs only while the object is"
                + " built and passes. Static methods - factories, reconstitution - and methods that return a value"
                + " without setting a field are queries and pass. A method declared by a type in the namespace of the"
                + " aggregate-root role's own marker - the vocabulary's base, such as its domain-event bookkeeping that a"
                + " publisher clears after publishing - is not the aggregate's behaviour and passes. A change made by"
                + " writing to storage directly, past the aggregate, is not a call and is not seen. An"
                + " empty selection passes.");

    /// <summary>Why calling the aggregate method changes the aggregate's state, or <c>null</c> when it does not.</summary>
    private static string? StateChangeOf(MethodBase target)
    {
        if (target is not MethodInfo method || method.IsStatic)
        {
            return null;
        }

        if (method.IsSpecialName && method.Name.StartsWith("set_", StringComparison.Ordinal))
        {
            var init = method.ReturnParameter.GetRequiredCustomModifiers()
                .Any(m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit");
            return init ? null : "a property setter";
        }

        if (method.ReturnType == typeof(void) || method.ReturnType == typeof(System.Threading.Tasks.Task)
            || method.ReturnType == typeof(System.Threading.Tasks.ValueTask))
        {
            return "it returns no value";
        }

        var owner = method.DeclaringType!;
        foreach (var (code, operand) in IntraClassCalls.IlInstructions(method))
        {
            if ((code == System.Reflection.Emit.OpCodes.Stfld) && operand is FieldInfo field
                && field.DeclaringType is { } declaring && declaring.IsAssignableFrom(owner))
            {
                return $"it writes the field {field.Name}";
            }
        }

        return null;
    }

    /// <summary>How a call spells an enum by its member name, or <c>null</c>; <paramref name="spelled"/> is the enum.</summary>
    private static string? EnumNameUse(MethodBase call, Type? boxedEnum, Func<Type?, bool> innerEnum, out Type? spelled)
    {
        spelled = null;
        if (call is MethodInfo { IsGenericMethod: true } generic)
        {
            var argument = generic.GetGenericArguments().FirstOrDefault(innerEnum);
            if (argument is not null && (call.DeclaringType == typeof(System.Enum) || call.Name == "AppendFormatted"))
            {
                spelled = argument;
                return call.Name == "AppendFormatted" ? "interpolates" : $"calls Enum.{call.Name} on";
            }
        }

        if (boxedEnum is null)
        {
            return null;
        }

        spelled = boxedEnum;
        if (call.Name == "ToString")
        {
            return "calls ToString on";
        }

        var owner = call.DeclaringType;
        if (owner == typeof(string) && call.Name is "Concat" or "Format" or "Join"
            || owner?.FullName == "System.Text.StringBuilder" && call.Name is "Append" or "AppendFormat"
            || owner?.FullName is "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler")
        {
            return $"formats into text ({owner!.Name}.{call.Name})";
        }

        return null;
    }

    private static bool IsGetHandler(MethodInfo method, FrameworkTypes roles, bool byPrefix, bool routesActions) =>
        (!method.IsSpecialName && roles.GetMappingAttributeTypes.Any(entry => CarriesMapping(method, entry, roles, routesActions)))
        || (byPrefix && method.IsPublic && !method.IsStatic && roles.GetHandlerNamePrefixes.Any(p => p.Length > 0 && method.Name.StartsWith(p, StringComparison.Ordinal)));

    /// <summary>
    /// Whether the method carries an attribute of one GET-mapping entry: a plain entry by its type (derived types
    /// included), an entry <c>&lt;attribute&gt;#&lt;property&gt;=&lt;value&gt;</c> only when that property of the
    /// attribute holds the value - a string, or a member of a sequence, compared ignoring case. An entry
    /// <c>&lt;attribute&gt;#&lt;property&gt;=</c> without a value matches an action of a class that routes its
    /// public methods - none of the method's attributes of that type holds a value, carrying none included.
    /// </summary>
    private static bool CarriesMapping(MethodInfo method, string entry, FrameworkTypes roles, bool routesActions)
    {
        var hash = entry.IndexOf('#', StringComparison.Ordinal);
        if (hash < 0)
        {
            return method.GetCustomAttributesData().Any(a => DcaMarkers.IsAssignableToByName(a.AttributeType, entry));
        }

        var type = entry[..hash];
        var property = entry[(hash + 1)..].Split('=', 2);
        var namesNoMethod = property[1].Length == 0;
        if (namesNoMethod && (!routesActions || !method.IsPublic || method.IsStatic
            || method.GetCustomAttributesData().Any(a => roles.NonActionAttributeTypes.Any(n => DcaMarkers.IsAssignableToByName(a.AttributeType, n)))))
        {
            return false;
        }

        if (!method.GetCustomAttributesData().Any(a => DcaMarkers.IsAssignableToByName(a.AttributeType, type)))
        {
            return namesNoMethod;
        }

        object[] attributes;
        try
        {
            attributes = method.GetCustomAttributes(inherit: false);
        }
        catch (Exception e) when (e is TypeLoadException or System.IO.FileNotFoundException or System.IO.FileLoadException or CustomAttributeFormatException)
        {
            return false;
        }

        var values = attributes
            .Where(a => DcaMarkers.IsAssignableToByName(a.GetType(), type))
            .Select(a => a.GetType().GetProperty(property[0])?.GetValue(a));
        return namesNoMethod ? !values.Any(HoldsAny) : values.Any(value => Holds(value, property[1]));
    }

    private static bool HoldsAny(object? value) => value switch
    {
        null => false,
        string single => single.Length > 0,
        System.Collections.IEnumerable many => many.Cast<object?>().Any(HoldsAny),
        _ => true,
    };

    private static bool Holds(object? value, string expected) => value switch
    {
        null => false,
        string single => string.Equals(single, expected, StringComparison.OrdinalIgnoreCase),
        System.Collections.IEnumerable many => many.Cast<object?>().Any(each => Holds(each, expected)),
        _ => string.Equals(value.ToString(), expected, StringComparison.OrdinalIgnoreCase),
    };

    /// <summary>The command type an input-port call takes, or <c>null</c> when the call is no such call.</summary>
    private static string? CommandTakenBy(MethodBase call, DcaMarkers markers)
    {
        if (call.DeclaringType is null || !markers.Is(nameof(DcaMarkers.InputPort), call.DeclaringType))
        {
            return null;
        }

        return call.GetParameters()
            .Select(p => p.ParameterType)
            .FirstOrDefault(type => markers.Is("Command", type))?.Name.Split('`')[0];
    }

    /// <summary>A use case implementation: a class (never an interface) behind an <see cref="IInputPort"/>.</summary>
    private static bool IsUseCaseImplementation(DcaArchitecture arch, IType type) =>
        type is Class && !type.IsGenericParameter && IsRole(arch, type, nameof(DcaMarkers.InputPort));

    private static bool IsRole(DcaArchitecture arch, IType type, string role) =>
        arch.Layout.Markers.Is(role, type) || arch.Layout.Markers.Is(role, arch.RuntimeType(type));

    /// <summary>The roles whose types are the domain's own concepts, the types a port's signatures name.</summary>
    private static readonly string[] DomainTypeRoles =
    {
        nameof(DcaMarkers.AggregateRoot), nameof(DcaMarkers.Owned), nameof(DcaMarkers.Entity), nameof(DcaMarkers.Value),
        nameof(DcaMarkers.Id), nameof(DcaMarkers.DomainEvent), nameof(DcaMarkers.Specification),
    };

    /// <summary>
    /// DCA-HEX-022 (experimental). An output port serves one concept: its methods, linked by the domain types their
    /// signatures share, form one connected group. Two groups that share no domain type are two concepts behind one
    /// interface - the port is two ports.
    /// </summary>
    public IDcaRule OutputPortsServeOneConcept() =>
        DcaRule.Check(
            "DCA-HEX-022",
            "An output port that serves unrelated concepts is two ports",
            "An output port is one conversation the application holds with the outside - one aggregate's persistence"
                + " or one external capability. When its methods fall into groups whose signatures share no domain type,"
                + " the port serves unrelated concepts: each group changes for its own concept, every adapter implements"
                + " both, and every caller depends on a concept it does not use. The size of the port is not the signal;"
                + " the concepts its signatures name are",
            arch =>
            {
                var markers = arch.Layout.Markers;
                var vocabulary = VocabularyNamespaces(markers);
                bool DomainType(Type t) =>
                    !t.IsPrimitive && t != typeof(string) && t != typeof(decimal) && !t.IsGenericParameter
                    && t.Namespace is { } ns && !vocabulary.Contains(ns)
                    && !ns.StartsWith("System", StringComparison.Ordinal) && !ns.StartsWith("Microsoft", StringComparison.Ordinal)
                    && (arch.InLayer(t, DcaLayout.Layer.Domain) || DomainTypeRoles.Any(r => markers.Is(r, t)));

                var violations = new List<string>();
                foreach (var port in arch.RuntimeTypes()
                    .Where(t => t.IsInterface && markers.Is(nameof(DcaMarkers.OutputPort), t)
                        && !(t.Namespace is { } ns && vocabulary.Contains(ns)))
                    .OrderBy(PortName, StringComparer.Ordinal))
                {
                    var typesOf = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                    foreach (var (key, involved) in InvolvedBySignature(port))
                    {
                        var domain = involved.Where(DomainType).Distinct().ToList();
                        if (key.EndsWith("()", StringComparison.Ordinal) && domain.Count > 0
                            && domain.All(t => markers.Is(nameof(DcaMarkers.Id), t)))
                        {
                            domain.Clear();
                        }

                        domain.AddRange(domain.Select(d => ElementOf(d, DomainType)).OfType<Type>().ToList());
                        typesOf[key] = new SortedSet<string>(domain.Select(SimpleName), StringComparer.Ordinal);
                    }

                    var groups = ConceptGroups(typesOf);
                    if (groups.Count > 1)
                    {
                        violations.Add($"{PortName(port)} has {groups.Count} method groups that share no domain type: {string.Join("; ", groups)}");
                    }
                }

                DcaRule.Fail(
                    "An output port that serves unrelated concepts is two ports",
                    violations,
                    "split the port along the groups, one port per concept, each named for it");
            })
        .Experimental()
        .Selecting(
            "Every interface in the loaded assemblies assignable to the output-port role - repositories, stores,"
                + " gateways, event publishers and every other output port alike - with its methods, the methods of the"
                + " interfaces it extends included with their type arguments; property getters count as methods by their"
                + " return type. The vocabulary's own interfaces are not selected. The domain types of a method are the"
                + " types its parameters and its return type name, unwrapped from generic containers such as Task,"
                + " IEnumerable or a result type, arrays and nullables, that sit in the domain layer or carry an"
                + " aggregate-root, owned, entity, value, id, domain-event or specification role; primitives, strings, BCL"
                + " and framework types and the vocabulary's own types are none.")
        .Checking(
            "The methods of each port, linked when their signatures share a domain type, form at most one connected"
                + " group. A port with one method passes; a method whose signature names no domain type is in no group, it"
                + " neither links nor splits; overloads naming the same type are linked; a parameterless method naming identities only - the"
                + " implementation's own identity - is in no group; a first-class collection (a type whose fields hold"
                + " exactly one other domain type, in a collection or an array) names its element type too. Whether the one group is one"
                + " purpose, and whether the port mirrors one implementation, is not checked - that is for the review.");

    /// <summary>
    /// DCA-HEX-023 (experimental). An output port is the domain's contract with the outside and speaks the model: no
    /// signature of it names a type of the platform's file, stream or socket API, nor the platform's I/O failure.
    /// </summary>
    public IDcaRule OutputPortsCarryNoMediumType() =>
        DcaRule.Of(
            "DCA-HEX-023",
            "An output port carries no type of the medium it reaches",
            "A port is the domain's contract with the outside; it speaks the model - the aggregate, its values, a read"
                + " model. A port that hands over the medium - a file, a path, a stream, a socket, the failure of reading"
                + " one - leaves the translation from the medium into the model to its caller, and the caller is the"
                + " application and in the end the domain: the adapter only moves bytes, the format's grammar moves"
                + " inward. The adapter behind the port reads the medium and returns the model",
            arch =>
            {
                var markers = arch.Layout.Markers;
                var vocabulary = VocabularyNamespaces(markers);
                return SelectionArchRule.ForEach(
                    "output ports should carry no type of the medium they reach",
                    () => arch.RuntimeTypes()
                        .Where(t => t.IsInterface && markers.Is(nameof(DcaMarkers.OutputPort), t)
                            && !(t.Namespace is { } ns && vocabulary.Contains(ns))),
                    PortName,
                    port => InvolvedBySignature(port)
                        .Select(entry => (Method: entry.Key, Media: entry.Value.Where(IsMediumType)
                            .Select(TypeName).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList()))
                        .Where(m => m.Media.Count > 0)
                        .Select(m => $"{PortName(port)}.{m.Method} carries {string.Join(", ", m.Media)}"));
            })
        .Experimental()
        .Selecting(
            "Every interface in the loaded assemblies assignable to the output-port role - repositories, stores,"
                + " gateways, event publishers and every other output port alike - with its methods, the methods of the"
                + " interfaces it extends included with their type arguments; property getters count as methods by their"
                + " return type. The methods of platform interfaces (System..) and the vocabulary's own interfaces are not"
                + " selected. Of each method its parameter types and its return type are read, unwrapped from generic"
                + " arguments, arrays and by-ref at any depth, so Task<Stream>, IEnumerable<FileInfo> and TextReader[]"
                + " count. .NET has no throws clause: a failure the method throws is not in its signature and is not read.")
        .Checking(
            "None of those types is a type of the platform's file, stream or socket API, nor the platform's I/O"
                + " failure: a type assignable to System.IO.FileSystemInfo (FileInfo, DirectoryInfo), System.IO.Stream,"
                + " System.IO.TextReader or System.IO.TextWriter, any type in System.Net.Sockets.., and a type"
                + " assignable to System.IO.IOException wrapped in the return type. A path is a string in .NET and is not"
                + " seen. A"
                + " port extending IDisposable or IAsyncDisposable is not reported for its inherited Dispose. The"
                + " implementations of the ports are not selected; an adapter reads and writes the medium freely. Each"
                + " method that names such a type is reported with the types it names. An empty selection passes.",
            "let the port take and return the model - the aggregate, its values or a read model - and translate the"
                + " medium in the adapter that implements it");

    private static readonly Type[] MediumSupertypes =
    {
        typeof(System.IO.FileSystemInfo), typeof(System.IO.Stream), typeof(System.IO.TextReader),
        typeof(System.IO.TextWriter), typeof(System.IO.IOException),
    };

    /// <summary>A type of the platform's file, stream or socket API, or its I/O failure.</summary>
    internal static bool IsMediumType(Type type) =>
        !type.IsGenericParameter
        && (MediumSupertypes.Any(m => m.IsAssignableFrom(type))
            || (type.Namespace is { } ns && DcaLayout.IsBelow(ns, "System.Net.Sockets")));

    private static string TypeName(Type type) => $"{type.Namespace}.{SimpleName(type)}";

    /// <summary>
    /// The element type of a first-class collection: a type whose instance fields name exactly one other domain type,
    /// held in a collection or an array.
    /// </summary>
    private static Type? ElementOf(Type type, Func<Type, bool> domainType)
    {
        var named = new HashSet<Type>();
        var collection = false;
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            var domain = Involved(field.FieldType).Where(t => t != type && domainType(t)).ToList();
            if (domain.Count > 0 && (field.FieldType.IsArray
                || (field.FieldType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(field.FieldType))))
            {
                collection = true;
            }

            named.UnionWith(domain);
        }

        return collection && named.Count == 1 ? named.First() : null;
    }

    /// <summary>The namespaces of the vocabulary's marker types: its own generic types are no domain types.</summary>
    private static HashSet<string> VocabularyNamespaces(DcaMarkers markers)
    {
        var namespaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in markers.Roles())
        {
            foreach (var type in markers.Marker(role.Key).ValuesOf(DcaMarker.Kind.Type))
            {
                var dot = type.LastIndexOf('.');
                if (dot > 0)
                {
                    namespaces.Add(type[..dot]);
                }
            }
        }

        return namespaces;
    }

    /// <summary>
    /// Each instance method of an interface, the methods of the interfaces it extends included with their type
    /// arguments, worded with its parameter types, with the types its parameters and its return type name - unwrapped
    /// from generic arguments, arrays and by-ref. Property getters count as methods.
    /// </summary>
    internal static SortedDictionary<string, List<Type>> InvolvedBySignature(Type port)
    {
        var typesOf = new SortedDictionary<string, List<Type>>(StringComparer.Ordinal);
        foreach (var method in new[] { port }.Concat(port.GetInterfaces())
            .Where(i => !(i.Namespace is { } ns && ns.StartsWith("System", StringComparison.Ordinal)))
            .SelectMany(i => i.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)))
        {
            var key = $"{method.Name}({string.Join(", ", method.GetParameters().Select(p => SimpleName(p.ParameterType)))})";
            var types = typesOf.TryGetValue(key, out var known) ? known : typesOf[key] = new List<Type>();
            types.AddRange(method.GetParameters().Select(p => p.ParameterType).Append(method.ReturnType).SelectMany(Involved));
        }

        return typesOf;
    }

    /// <summary>The types a signature type names - itself, its type arguments, array and by-ref elements.</summary>
    private static IEnumerable<Type> Involved(Type type)
    {
        if (type.HasElementType)
        {
            foreach (var t in Involved(type.GetElementType()!))
            {
                yield return t;
            }

            yield break;
        }

        yield return type;
        if (type.IsGenericType)
        {
            foreach (var t in type.GetGenericArguments().SelectMany(Involved))
            {
                yield return t;
            }
        }
    }

    private static string SimpleName(Type type) => type.Name.Split('`')[0].TrimEnd('&');

    private static string PortName(Type port) => $"{port.Namespace}.{SimpleName(port)}";

    /// <summary>
    /// The connected groups of the methods that name a domain type - two methods are linked when they name one type -
    /// each worded with its methods and the types that hold it together, in a stable order. Methods naming no domain
    /// type are in no group.
    /// </summary>
    internal static List<string> ConceptGroups(IReadOnlyDictionary<string, SortedSet<string>> typesOf)
    {
        var parent = new Dictionary<string, string>(StringComparer.Ordinal);
        string Find(string m) => parent[m] == m ? m : Find(parent[m]);
        var firstWith = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (method, types) in typesOf)
        {
            if (types.Count == 0)
            {
                continue;
            }

            parent.TryAdd(method, method);
            foreach (var type in types)
            {
                if (firstWith.TryGetValue(type, out var other))
                {
                    parent[Find(method)] = Find(other);
                }
                else
                {
                    firstWith[type] = method;
                }
            }
        }

        return parent.Keys.GroupBy(Find)
            .Select(g =>
                $"{{{string.Join(", ", g.OrderBy(x => x, StringComparer.Ordinal))}}} held by "
                + string.Join(", ", g.SelectMany(m => typesOf[m]).Distinct().OrderBy(x => x, StringComparer.Ordinal)))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
    }
}
