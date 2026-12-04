using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using DomainCentric.BuildingBlocks.Ddd.Strategic;
using DomainCentric.BuildingBlocks.Ddd.Strategic.Relationships;
using Attribute = System.Attribute;

namespace DomainCentric.ArchRules.Rules;

/// <summary>
/// Rules for the executable Context Map.
/// </summary>
/// <remarks>
/// <para>The context map is declared as attributes on the context marker classes, each side declaring
/// only what it controls: <c>[Upstream]</c> / <c>[ExternalUpstream]</c> on the downstream side,
/// <c>[Partnership]</c> on both sides, <c>[OpenHostService]</c> on the upstream side. These rules prove
/// the declarations consistent with each other and with the actual code. Organizational patterns
/// (Customer–Supplier etc.) are deliberately not machine-classified; Separate Ways is the absence of
/// any declaration.</para>
/// <para><c>DCA-MAP-006</c> (agreement between the upstream declarations and a module system's declared
/// allowed dependencies) is carried under the same id as in Java and selects nothing until a project
/// configures <c>ModuleDeclarationAttributeTypes</c> — .NET draws module boundaries with projects rather
/// than with an attribute, so no preset names one.</para>
/// </remarks>
public sealed class ContextMapRules : IDcaRuleSet
{
    /// <summary>Java rules of this set that have no .NET counterpart (id → title and reason).</summary>
    public static readonly IReadOnlyDictionary<string, DcaRules.NotApplicableRule> NotApplicable = new Dictionary<string, DcaRules.NotApplicableRule>();

    public ContextMapRules(DcaLayout layout)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        Rules = new IDcaRule[]
        {
            DeclarationsOnlyOnBoundedContexts(),
            ExternalUpstreamsWellFormed(),

            UpstreamsReferenceExistingContexts(),
            UpstreamsUniquePerContextAndChannel(),
            UpstreamsAgreeWithModuleDependencies(),
            ImplementedUpstreamsBackedByCode(),
            AntiCorruptionLayerStaysInAdapter(),
            ConformistNeverReachesDomain(),
            ExternalContractTypesRespectTranslation(),
            CrossContextDependenciesRequireDeclaration(),
            PartnershipsSymmetric(),
            DisplayDeclaredContextMap(),
            AllowedDependenciesBackedByCode(),
        };
    }

    public string Name => "contextmap";

    public IReadOnlyList<IDcaRule> Rules { get; }

    /// <summary>The layout this rule set was built for.</summary>
    public DcaLayout Layout { get; }

    // ---------------------------------------------------------------------------------------------
    // Declaration well-formedness
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// DCA-MAP-001. Looks at every namespace below the root that a loaded type lives in, its ancestors
    /// included — not only at the resolved context roots — so a relationship declared on a nested namespace
    /// (a use-case namespace, a feature, a grouping namespace) is reported instead of being silently ignored
    /// by every other rule and by the renderer. The namespace that carries the declaration must itself be
    /// the <c>[BoundedContext]</c>.
    /// </summary>
    public static IDcaRule DeclarationsOnlyOnBoundedContexts() =>
        DcaRule.Check(
            "DCA-MAP-001",
            "Upstream, ExternalUpstream, and Partnership may only be declared on bounded context namespaces",
            "Context map declarations are reserved for bounded contexts — only a context can be downstream of,"
                + " or partner with, another",
            arch =>
            {
                var violations = new List<string>();
                foreach (var ns in arch.NamespacesBelowRoot())
                {
                    if (arch.NamespaceAttribute<BoundedContextAttribute>(ns) is not null)
                    {
                        continue;
                    }
                    RequireNoDeclaration<UpstreamAttribute>(arch, ns, "[Upstream]", violations);
                    RequireNoDeclaration<ExternalUpstreamAttribute>(arch, ns, "[ExternalUpstream]", violations);
                    RequireNoDeclaration<PartnershipAttribute>(arch, ns, "[Partnership]", violations);
                }
                DcaRule.Fail("Context map declarations are reserved for bounded contexts", violations);
            })
        .Selecting(
            "Every namespace at or below the root namespace that a loaded type lives in,"
                + " its ancestors included, that carries no marker class with [BoundedContext]."
                + " The resolved context roots themselves are skipped.")
        .Checking(
            "No class residing exactly in the namespace declares [Upstream], [ExternalUpstream] or"
                + " [Partnership]. A declaration on a nested namespace (a use-case, feature or grouping"
                + " namespace) is reported; whether a declaration is well-formed is left to the other"
                + " rules.");

    private static void RequireNoDeclaration<T>(DcaArchitecture arch, string ns, string label, List<string> violations)
        where T : Attribute
    {
        if (arch.NamespaceAttributes<T>(ns).Count > 0)
        {
            violations.Add("Namespace '" + ns + "' declares " + label
                + " but is not a [BoundedContext] — context map declarations are reserved for bounded contexts;"
                + " declare the relationship on the context's root namespace");
        }
    }

    /// <summary>DCA-MAP-002.</summary>
    public static IDcaRule ExternalUpstreamsWellFormed() =>
        DcaRule.Check(
            "DCA-MAP-002",
            "ExternalUpstream declarations must be well-formed and unique per name and interaction",
            "The identity of an [ExternalUpstream] declaration is (name, interaction); internal contexts are"
                + " declared with [Upstream] instead",
            arch =>
            {
                var violations = new List<string>();
                var moduleNames = ModuleNames(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    var edges = new List<string>();
                    foreach (var e in arch.NamespaceAttributes<ExternalUpstreamAttribute>(ns))
                    {
                        if (string.IsNullOrWhiteSpace(e.Name))
                        {
                            violations.Add("Context '" + source + "' declares an [ExternalUpstream] with a blank name");
                        }
                        if (moduleNames.Contains(e.Name))
                        {
                            violations.Add("Context '" + source + "' declares external system '" + e.Name
                                + "', which is an internal bounded context module — use [Upstream] for internal contexts");
                        }
                        var edge = e.Name + " :: " + e.Interaction;
                        if (edges.Contains(edge))
                        {
                            violations.Add("Context '" + source + "' declares external system edge '" + edge
                                + "' more than once — the identity of an [ExternalUpstream] declaration is (name, interaction)");
                        }
                        edges.Add(edge);
                    }
                }
                DcaRule.Fail("ExternalUpstream declarations must be well-formed and unique per name and interaction", violations);
            })
        .Selecting(
            "Every [ExternalUpstream] declaration on the marker class of every namespace"
                + " carrying [BoundedContext], reading Name and Interaction. Planned"
                + " declarations are included.")
        .Checking(
            "Name is not blank and is not the name of an internal bounded context (a"
                + " context's namespace relative to the root namespace), and the pair (name,"
                + " interaction) occurs at most once per declaring context. The same external"
                + " system declared by two different contexts is not reported; Translation"
                + " and ContractNamespaces are not checked here.");

    /// <summary>DCA-MAP-004.</summary>
    public static IDcaRule UpstreamsReferenceExistingContexts() =>
        DcaRule.Check(
            "DCA-MAP-004",
            "Upstream declarations must reference an existing bounded context and never the declaring context itself",
            "A dangling or self-referencing upstream edge describes a relationship that cannot exist",
            arch =>
            {
                var violations = new List<string>();
                var moduleNames = ModuleNames(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var u in arch.NamespaceAttributes<UpstreamAttribute>(ns))
                    {
                        if (!moduleNames.Contains(u.Context))
                        {
                            violations.Add("Context '" + source + "' declares [Upstream(\"" + u.Context
                                + "\")] but no bounded context module with that name exists (known: "
                                + string.Join(", ", moduleNames) + ")");
                        }
                        if (u.Context == source)
                        {
                            violations.Add("Context '" + source + "' declares itself as its own upstream");
                        }
                    }
                }
                DcaRule.Fail("Upstream declarations must reference an existing bounded context", violations);
            })
        .Selecting(
            "Every [Upstream] declaration on the marker class of every namespace carrying"
                + " [BoundedContext], reading Context. Planned declarations are included.")
        .Checking(
            "Context names an existing bounded context - a namespace whose marker class carries"
                + " [BoundedContext], identified by its name relative to the root namespace - and"
                + " is not the declaring context itself. Whether any code depends on the target"
                + " is not established here.");

    /// <summary>DCA-MAP-005.</summary>
    public static IDcaRule UpstreamsUniquePerContextAndChannel() =>
        DcaRule.Check(
            "DCA-MAP-005",
            "Upstream declarations must be unique per context and channel, and via must not be empty",
            "The identity of an [Upstream] declaration is (context, via); different translations per channel"
                + " require separate attributes",
            arch =>
            {
                var violations = new List<string>();
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    var edges = new List<string>();
                    foreach (var u in arch.NamespaceAttributes<UpstreamAttribute>(ns))
                    {
                        if (u.Via.Count == 0)
                        {
                            violations.Add("Context '" + source + "': [Upstream(\"" + u.Context
                                + "\")] declares no channel — via must not be empty");
                        }
                        foreach (var channel in u.Via)
                        {
                            var edge = u.Context + " :: " + ChannelName(arch, channel);
                            if (edges.Contains(edge))
                            {
                                violations.Add("Context '" + source + "' declares (context, channel) '" + edge
                                    + "' more than once — the identity of an [Upstream] declaration is (context, via);"
                                    + " different translations per channel require separate attributes");
                            }
                            edges.Add(edge);
                        }
                    }
                }
                DcaRule.Fail("Upstream declarations must be unique per context and channel", violations);
            })
        .Selecting(
            "Every [Upstream] declaration on the marker class of every namespace carrying"
                + " [BoundedContext], reading Context and Via. Planned declarations are"
                + " included.")
        .Checking(
            "Via holds at least one channel, and the pair (context, channel) - the"
                + " channel resolved to the layout's Api or Events segment name - occurs at"
                + " most once among the declarations of one context. Two declarations towards"
                + " the same context on different channels are allowed; the same context and"
                + " channel declared twice, even with different translations, is reported.");

    // ---------------------------------------------------------------------------------------------
    // Consistency with the code
    // ---------------------------------------------------------------------------------------------

    /// <summary>DCA-MAP-007.</summary>
    /// <summary>DCA-MAP-006: the context map and the module boundary must describe the same edges.</summary>
    private IDcaRule UpstreamsAgreeWithModuleDependencies() =>
        DcaRule.Check(
            "DCA-MAP-006",
            "Upstream declarations and the module declaration's allowed dependencies must agree",
            "Neither the context map nor the module boundary may know more than the other — an edge"
                + " that exists only on one side is stale",
            arch =>
            {
                var declarations = ModuleDeclarationTypes(arch);
                if (declarations.Count == 0)
                {
                    return;
                }

                var violations = new List<string>();
                var moduleNames = ModuleNames(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    var declared = DeclaredEdges(arch, ns);
                    var carried = ModuleDeclarationsOn(arch, ns, declarations);
                    if (declared.Count > 0 && carried.Count == 0)
                    {
                        violations.Add("Context '" + source + "': module declaration missing on '" + source
                            + "', allowed dependencies unknown - it declares [Upstream] edges "
                            + Listed(declared)
                            + " but its marker class carries none of the configured module declaration"
                            + " attributes; declare the module there so both sides can be compared");
                        continue;
                    }

                    var allowed = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var entry in AllowedDependencies(carried))
                    {
                        var normalized = Regex.Replace(entry, @"\s*::\s*", " :: ").Trim();
                        if (normalized.Contains(" :: ", StringComparison.Ordinal)
                            && moduleNames.Contains(normalized.Split(" :: ")[0]))
                        {
                            allowed.Add(normalized);
                        }
                    }

                    if (!declared.SetEquals(allowed))
                    {
                        violations.Add("Context '" + source + "': [Upstream] declarations " + Listed(declared)
                            + " and the module declaration's allowedDependencies named-interface entries "
                            + Listed(allowed)
                            + " must describe the same edges — neither side may know more than the other");
                    }
                }

                DcaRule.Fail("Upstream declarations and the module declaration must agree", violations);
            })
        .Selecting(
            "Every namespace carrying [BoundedContext], provided the layout configures at least one"
                + " module declaration attribute (a module system's per-module declaration) that is in"
                + " the loaded assemblies; reads its [Upstream] declarations (Context, Via; Planned"
                + " included) and, reflectively, the AllowedDependencies property of every configured"
                + " module declaration the marker class carries. Without a configured and loadable"
                + " module declaration the rule selects nothing and passes - which is the default here,"
                + " because .NET draws module boundaries with projects and no preset names an attribute.")
        .Checking(
            "The set of declared edges 'context :: channel' equals the set of AllowedDependencies"
                + " entries of the form 'module :: named-interface' whose module is a bounded context,"
                + " whitespace around '::' normalized. Entries without '::' and entries naming a"
                + " non-context module are ignored. A context that declares [Upstream] edges but whose"
                + " marker class carries none of the configured module declaration attributes is"
                + " reported once, as a missing module declaration with unknown allowed dependencies -"
                + " its edges are not compared; a context without [Upstream] declarations and without a"
                + " module declaration has nothing to compare and passes.");

    /// <summary>
    /// DCA-MAP-014 (experimental). A module declares only the dependencies it uses: every entry of a module
    /// declaration's allowed dependencies is backed by a type of the module that depends on the named module (or
    /// its named interface). Like DCA-MAP-006 it reads the configured module-declaration attributes reflectively
    /// and selects nothing where none is configured.
    /// </summary>
    private IDcaRule AllowedDependenciesBackedByCode() =>
        DcaRule.Check(
            "DCA-MAP-014",
            "Every allowed dependency of a module declaration must be backed by an actual code dependency",
            "A context declares only the dependencies it uses. An allowed dependency no code uses is a stale"
                + " edge: the module boundary claims a relationship the code does not have, and the next"
                + " dependency on that module passes without anyone deciding it",
            arch =>
            {
                var declarations = ModuleDeclarationTypes(arch);
                if (declarations.Count == 0)
                {
                    return;
                }

                var violations = new List<string>();
                var modules = ModuleNamespacesByName(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    var planned = PlannedEdges(arch, ns);
                    foreach (var entry in AllowedDependencies(ModuleDeclarationsOn(arch, ns, declarations))
                        .Select(e => Regex.Replace(e, @"\s*::\s*", " :: ").Trim())
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(e => e, StringComparer.Ordinal))
                    {
                        if (planned.Contains(entry))
                        {
                            continue;
                        }

                        var parts = entry.Split(" :: ", 2);
                        if (!modules.TryGetValue(parts[0], out var module) || module == ns)
                        {
                            continue;
                        }

                        var target = parts.Length == 1 || parts[1] == "*" ? module : module + "." + parts[1];
                        var backed = TypesBelow(arch, ns).Any(t => t.Dependencies.Any(d =>
                            d.Target.Namespace is { } targetNamespace
                            && !IsBelow(d.Target, ns)
                            && (string.Equals(targetNamespace.FullName, target, StringComparison.OrdinalIgnoreCase)
                                || targetNamespace.FullName.StartsWith(target + ".", StringComparison.OrdinalIgnoreCase))));
                        if (!backed)
                        {
                            violations.Add("Context '" + source + "': the module declaration allows '" + entry
                                + "' but no type of the context depends on " + target);
                        }
                    }
                }

                DcaRule.Fail(
                    "Every allowed dependency of a module declaration must be backed by an actual code dependency",
                    violations,
                    "remove the entry from the module declaration, or add it back when code first needs it");
            })
        .Experimental()
        .Selecting(
            "Every namespace carrying [BoundedContext], provided the layout configures at least one module"
                + " declaration attribute (a module system's per-module declaration) that is in the loaded"
                + " assemblies; reads, reflectively, the AllowedDependencies entries of every configured module"
                + " declaration the marker class carries. Entries that name an edge of a Planned [Upstream]"
                + " declaration, and entries whose module is neither a bounded context nor a module root of"
                + " the scan, are skipped. Without a configured and loadable module declaration the rule"
                + " selects nothing and passes - the default here, because .NET draws module boundaries with"
                + " projects, no preset names an attribute, and the compiler drops a project reference no"
                + " code uses, so the compiled assemblies carry no stale edge to compare.")
        .Checking(
            "For every entry - 'module', 'module :: *' or 'module :: named-interface', whitespace around '::'"
                + " normalized - at least one type below the context namespace has a direct dependency on a"
                + " type in the named module's namespace (a bounded context by its name, any other module root"
                + " by its last segment) or, for a named interface, in that segment below it, compared ignoring"
                + " case. Dependencies within the context itself do not count. Whether an undeclared"
                + " dependency exists is DCA-MAP-006's and the isolation rules' business, not this rule's.");

    public static IDcaRule ImplementedUpstreamsBackedByCode() =>
        DcaRule.Check(
            "DCA-MAP-007",
            "Implemented Upstream declarations must be backed by an actual code dependency",
            "A declared Implemented edge without any real dependency is stale (or premature — then it is Planned) and"
                + " would otherwise pass forever alongside an equally stale module boundary entry",
            arch =>
            {
                var violations = new List<string>();
                var namespacesByName = NamespacesByName(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var u in arch.NamespaceAttributes<UpstreamAttribute>(ns))
                    {
                        if (u.Status != UpstreamStatus.Implemented || !namespacesByName.TryGetValue(u.Context, out var targetNs))
                        {
                            continue;
                        }
                        foreach (var channel in u.Via)
                        {
                            var channelNs = targetNs + "." + ChannelName(arch, channel);
                            var exists = TypesBelow(arch, ns).Any(t => DependsOnNamespace(t, channelNs));
                            if (!exists)
                            {
                                violations.Add("Context '" + source + "' declares [Upstream(\"" + u.Context + "\", via = "
                                    + ChannelName(arch, channel) + ")] as Implemented, but no type in '" + ns + "' depends on '"
                                    + channelNs + "' — implement the dependency, mark the declaration Status = Planned, or remove it");
                            }
                        }
                    }
                }
                DcaRule.Fail("Implemented Upstream declarations must be backed by an actual code dependency", violations);
            })
        .Selecting(
            "Every [Upstream] declaration with Status Implemented on the marker class"
                + " of every namespace carrying [BoundedContext] whose Context names an existing"
                + " bounded context, reading Via. Planned declarations and declarations"
                + " towards an unknown context are skipped.")
        .Checking(
            "For every channel in Via, at least one type anywhere below the declaring"
                + " context's namespace has a direct dependency on a type in the target"
                + " context's channel namespace (Api or Events per the layout) or below."
                + " Which layer holds the dependency is not checked here.");

    // ---------------------------------------------------------------------------------------------
    // Translation enforcement (channel-dependent)
    // ---------------------------------------------------------------------------------------------

    /// <summary>DCA-MAP-008.</summary>
    public IDcaRule AntiCorruptionLayerStaysInAdapter() =>
        DcaRule.Check(
            "DCA-MAP-008",
            "Anti-Corruption Layer: upstream contract types must stay inside the matching adapter",
            "The ACL sits where the dependency crosses the boundary — outgoing adapters for synchronous API calls,"
                + " incoming adapters for consumed events — and translates the upstream contract into the context's"
                + " own model there",
            arch =>
            {
                var violations = new List<string>();
                var namespacesByName = NamespacesByName(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var u in arch.NamespaceAttributes<UpstreamAttribute>(ns))
                    {
                        if (u.Translation != Translation.AntiCorruptionLayer || !namespacesByName.TryGetValue(u.Context, out var targetNs))
                        {
                            continue;
                        }
                        // Two questions: only an Implemented declaration demands that a translation site exists; whatever
                        // code depends on the upstream is placed correctly whatever the status, Planned included.
                        var demandsTranslationSite = u.Status == UpstreamStatus.Implemented;
                        foreach (var channel in u.Via)
                        {
                            var allowedAdapter = channel == Consumes.Api
                                ? OutgoingAdapterNamespace(ns)
                                : IncomingAdapterNamespace(ns);
                            var inAllowedAdapter = arch.InLayerOf(channel == Consumes.Api ? DcaLayout.Layer.OutgoingAdapter : DcaLayout.Layer.IncomingAdapter, ns);
                            var inOwnModel = arch.InLayerOf(DcaLayout.Layer.Domain, ns);
                            var inOwnApplication = arch.InLayerOf(DcaLayout.Layer.Application, ns);
                            var channelNs = targetNs + "." + ChannelName(arch, channel);
                            var translationSite = arch.Types.Where(inAllowedAdapter).Any(t => DependsOnNamespace(t, channelNs)
                                && t.Dependencies.Any(d => !ReferenceEquals(d.Target, t) && (inOwnModel(d.Target) || inOwnApplication(d.Target))));
                            if (demandsTranslationSite && !translationSite)
                            {
                                violations.Add("Context '" + source + "' needs translation evidence towards '" + u.Context + "' (" + ChannelName(arch, channel) + ") in " + allowedAdapter);
                            }

                            foreach (var type in TypesBelow(arch, ns).Where(t => !inAllowedAdapter(t)))
                            {
                                if (DependsOnNamespace(type, channelNs))
                                {
                                    violations.Add("Context '" + source + "' declares AntiCorruptionLayer towards '" + u.Context
                                        + "' (" + ChannelName(arch, channel) + ") — " + type.FullName + " uses upstream contract types"
                                        + " outside " + allowedAdapter + "; translate them there into the context's own model");
                                }
                            }
                        }
                    }
                }
                DcaRule.Fail("Anti-Corruption Layer: upstream contract types must stay inside the matching adapter", violations);
            })
        .Selecting(
            "Every [Upstream] declaration with Translation AntiCorruptionLayer on the"
                + " marker class of every namespace carrying [BoundedContext] whose Context"
                + " names an existing bounded context, reading Via and Status. Declarations"
                + " towards an unknown context are skipped.")
        .Checking(
            "Placement, whatever the status: no type below the declaring context's namespace"
                + " outside the matching adapter depends on a type in the target context's channel"
                + " namespace or below - the outgoing adapter (<context>.Adapter.Outgoing) for the Api"
                + " channel, the incoming adapter (<context>.Adapter.Incoming) for the Events channel."
                + " Presence, only for Status Implemented (as in DCA-MAP-007): each declared interaction"
                + " needs a type in that adapter depending on both that upstream channel and its own"
                + " Domain/Application; a Planned declaration without any such code passes. Multiple"
                + " upstream translators may share the namespace. Structure establishes a translation"
                + " site, not translation quality.");

    /// <summary>DCA-MAP-009.</summary>
    public IDcaRule ConformistNeverReachesDomain() =>
        DcaRule.Check(
            "DCA-MAP-009",
            "Conformist: upstream contract types must never reach the domain layer",
            "Conformism does not suspend domain purity — the domain layer stays free of foreign contract types",
            arch =>
            {
                var violations = new List<string>();
                var namespacesByName = NamespacesByName(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var u in arch.NamespaceAttributes<UpstreamAttribute>(ns))
                    {
                        if (u.Translation != Translation.Conformist || !namespacesByName.TryGetValue(u.Context, out var targetNs))
                        {
                            continue;
                        }
                        foreach (var channel in u.Via)
                        {
                            var channelNs = targetNs + "." + ChannelName(arch, channel);
                            foreach (var type in arch.Types.Where(arch.InLayerOf(DcaLayout.Layer.Domain, ns)))
                            {
                                if (DependsOnNamespace(type, channelNs))
                                {
                                    violations.Add("Context '" + source + "' conforms to '" + u.Context + "' (" + ChannelName(arch, channel)
                                        + "), but conformism does not suspend domain purity — " + type.FullName
                                        + " in the domain layer uses foreign contract types");
                                }
                            }
                        }
                    }
                }
                DcaRule.Fail("Conformist: upstream contract types must never reach the domain layer", violations);
            })
        .Selecting(
            "Every [Upstream] declaration with Translation Conformist on the marker class of"
                + " every namespace carrying [BoundedContext] whose Context names an existing"
                + " bounded context, reading Via. Status is not consulted: this is a placement"
                + " check on code that exists, so a Planned declaration is checked too - one"
                + " without any dependent code passes; declarations towards an unknown context are"
                + " skipped.")
        .Checking(
            "No type in the declaring context's domain layer (<context>.Domain and below)"
                + " depends on a type in the target context's channel namespace (Api or"
                + " Events per the layout) or below. Whether an implementation exists is DCA-MAP-007's"
                + " question, not this rule's. Application and adapter types may use"
                + " the upstream's contract types.");

    /// <summary>DCA-MAP-010.</summary>
    public IDcaRule ExternalContractTypesRespectTranslation() =>
        DcaRule.Check(
            "DCA-MAP-010",
            "External system contract types must respect the declared translation and interaction",
            "An external system's contract types are confined to the adapter where the exchange crosses the boundary"
                + " (ACL) or at least kept out of the domain (Conformist)",
            arch =>
            {
                // Without ContractNamespaces (wire-level contract, no vendor SDK) there is nothing to check —
                // the declaration then only documents the relationship.
                var violations = new List<string>();
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var e in arch.NamespaceAttributes<ExternalUpstreamAttribute>(ns))
                    {
                        if (e.ContractNamespaces.Length == 0)
                        {
                            continue;
                        }
                        if (e.Translation == Translation.AntiCorruptionLayer)
                        {
                            var allowedAdapter = e.Interaction == Interaction.Outbound
                                ? OutgoingAdapterNamespace(ns)
                                : IncomingAdapterNamespace(ns);
                            var inAllowedAdapter = arch.InLayerOf(e.Interaction == Interaction.Outbound ? DcaLayout.Layer.OutgoingAdapter : DcaLayout.Layer.IncomingAdapter, ns);
                            foreach (var type in TypesBelow(arch, ns).Where(t => !inAllowedAdapter(t)))
                            {
                                if (e.ContractNamespaces.Any(c => DependsOnNamespace(type, c)))
                                {
                                    violations.Add("Context '" + source + "' declares AntiCorruptionLayer towards external system '"
                                        + e.Name + "' (" + e.Interaction + ") — " + type.FullName + " uses its contract types ("
                                        + string.Join(", ", e.ContractNamespaces) + ") outside " + allowedAdapter);
                                }
                            }
                        }
                        else
                        {
                            foreach (var type in arch.Types.Where(arch.InLayerOf(DcaLayout.Layer.Domain, ns)))
                            {
                                if (e.ContractNamespaces.Any(c => DependsOnNamespace(type, c)))
                                {
                                    violations.Add("Context '" + source + "' conforms to external system '" + e.Name
                                        + "', but conformism does not suspend domain purity — " + type.FullName
                                        + " in the domain layer uses its contract types");
                                }
                            }
                        }
                    }
                }
                DcaRule.Fail("External system contract types must respect the declared translation and interaction", violations);
            })
        .Selecting(
            "Every [ExternalUpstream] declaration on the marker class of every namespace"
                + " carrying [BoundedContext] whose ContractNamespaces is not empty, reading"
                + " Translation and Interaction. Status is not consulted: this is a placement"
                + " check on code that exists, so a Planned declaration is checked too - one"
                + " without any dependent code passes. A declaration without ContractNamespaces"
                + " (wire-level contract, no vendor SDK) is skipped - it only documents the"
                + " relationship.")
        .Checking(
            "With AntiCorruptionLayer, no type below the declaring context's namespace"
                + " outside the matching adapter - <context>.Adapter.Outgoing for Outbound,"
                + " <context>.Adapter.Incoming for Inbound - depends on a type in any of the"
                + " contract namespaces or below. With any other translation (Conformist), no type in"
                + " <context>.Domain does. That the adapter actually translates the contract"
                + " is not established.");

    /// <summary>DCA-MAP-011.</summary>
    public static IDcaRule CrossContextDependenciesRequireDeclaration() =>
        DcaRule.Check(
            "DCA-MAP-011",
            "Cross-context dependencies on published interfaces require an Upstream declaration",
            "Every real dependency on a foreign Api/ or Events/ namespace is a context-map edge and must be declared as such",
            arch =>
            {
                var violations = new List<string>();
                var contexts = arch.BoundedContextNamespaces;
                foreach (var srcNs in contexts)
                {
                    var source = ShortName(arch, srcNs);
                    var declared = DeclaredEdges(arch, srcNs);
                    var sourceTypes = TypesBelow(arch, srcNs).ToList();
                    foreach (var tgtNs in contexts)
                    {
                        if (tgtNs == srcNs)
                        {
                            continue;
                        }
                        var target = ShortName(arch, tgtNs);
                        foreach (var channel in arch.Layout.PublishedSegments)
                        {
                            if (declared.Contains(target + " :: " + channel))
                            {
                                continue;
                            }
                            var channelNs = tgtNs + "." + channel;
                            foreach (var type in sourceTypes.Where(t => DependsOnNamespace(t, channelNs)))
                            {
                                violations.Add("Context '" + source + "' depends on '" + target + " :: " + channel
                                    + "' without declaring it (" + type.FullName + ") — add [Upstream(\"" + target
                                    + "\", Translation..., Consumes...)] to its context marker class");
                            }
                        }
                    }
                }
                DcaRule.Fail("Cross-context dependencies on published interfaces require an Upstream declaration", violations);
            })
        .Selecting(
            "Every ordered pair of two distinct namespaces carrying [BoundedContext],"
                + " combined with each published segment of the layout (Api, Events), for"
                + " which the source context declares no [Upstream] with Context naming the"
                + " target and Via containing that channel. Planned declarations count as"
                + " declared.")
        .Checking(
            "No type below the source context's namespace depends on a type in the"
                + " target context's channel namespace or below. Dependencies on a foreign"
                + " context's other namespaces (Domain, Application, Adapter) are not reported by"
                + " this rule.");

    // ---------------------------------------------------------------------------------------------
    // Partnership symmetry
    // ---------------------------------------------------------------------------------------------

    /// <summary>DCA-MAP-012.</summary>
    public static IDcaRule PartnershipsSymmetric() =>
        DcaRule.Check(
            "DCA-MAP-012",
            "Partnership declarations must reference an existing bounded context, never themselves, and must be symmetric",
            "A partnership is a mutual commitment — it exists only when both contexts declare it",
            arch =>
            {
                var violations = new List<string>();
                var namespacesByName = NamespacesByName(arch);
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var p in arch.NamespaceAttributes<PartnershipAttribute>(ns))
                    {
                        if (!namespacesByName.TryGetValue(p.Context, out var partnerNs))
                        {
                            violations.Add("Context '" + source + "' declares [Partnership(\"" + p.Context
                                + "\")] but no bounded context module with that name exists");
                            continue;
                        }
                        if (p.Context == source)
                        {
                            violations.Add("Context '" + source + "' declares a partnership with itself");
                            continue;
                        }
                        var reverse = arch.NamespaceAttributes<PartnershipAttribute>(partnerNs).Any(r => r.Context == source);
                        if (!reverse)
                        {
                            violations.Add("Partnership between '" + source + "' and '" + p.Context + "' is only declared on '"
                                + source + "' — partnerships are symmetric, add [Partnership(\"" + source + "\")] to '"
                                + p.Context + "'");
                        }
                    }
                }
                DcaRule.Fail("Partnership declarations must be symmetric and reference existing contexts", violations);
            })
        .Selecting(
            "Every [Partnership] declaration on the marker class of every namespace"
                + " carrying [BoundedContext], reading Context.")
        .Checking(
            "Context names an existing bounded context and is not the declaring"
                + " context itself, and the target context's marker class carries a"
                + " [Partnership] whose Context names the declaring context in turn. A"
                + " partnership grants no dependency permission - whether any code dependency"
                + " exists between the two contexts is not checked.");

    // ---------------------------------------------------------------------------------------------
    // Diagnostic
    // ---------------------------------------------------------------------------------------------

    /// <summary>DCA-MAP-013 — never fails.</summary>
    public static IDcaRule DisplayDeclaredContextMap() =>
        DcaRule.Informational(
            "DCA-MAP-013",
            "Diagnostic: Display declared context map",
            "Printing the declared edges makes the executable context map reviewable at a glance",
            arch =>
            {
                var observed = new List<string>();
                foreach (var ns in arch.BoundedContextNamespaces)
                {
                    var source = ShortName(arch, ns);
                    foreach (var u in arch.NamespaceAttributes<UpstreamAttribute>(ns))
                    {
                        foreach (var channel in u.Via)
                        {
                            observed.Add(source + " --[" + u.Translation + " / " + ChannelName(arch, channel) + "]--> " + u.Context);
                        }
                    }
                    foreach (var e in arch.NamespaceAttributes<ExternalUpstreamAttribute>(ns))
                    {
                        observed.Add(source + " --[" + e.Translation + " / " + e.Interaction + "]--> (external) " + e.Name);
                    }
                    foreach (var p in arch.NamespaceAttributes<PartnershipAttribute>(ns))
                    {
                        observed.Add(source + " <--[Partnership]--> " + p.Context);
                    }
                }
                return observed;
            })
        .Selecting(
            "Every [Upstream], [ExternalUpstream] and [Partnership] declaration on the"
                + " marker class of every namespace carrying [BoundedContext], reading Context"
                + " or Name, Translation, and Via or Interaction.")
        .Checking(
            "Informational - reports every declared edge in the rule's own outcome and never"
                + " fails; it carries no assertion. Status is not printed, so a Planned edge"
                + " is listed like an implemented one.");

    // ---------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------


    private static HashSet<string> ModuleNames(DcaArchitecture arch) =>
        new(arch.BoundedContextNamespaces.Select(arch.ContextName), StringComparer.Ordinal);

    /// <summary>
    /// Module names as a module declaration spells them: a bounded context by its name, any module root - the
    /// shared kernel included - by its last namespace segment.
    /// </summary>
    private static Dictionary<string, string> ModuleNamespacesByName(DcaArchitecture arch)
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in arch.ModuleRoots())
        {
            byName.TryAdd(root[(root.LastIndexOf('.') + 1)..], root);
        }

        if (arch.SharedKernelNamespace is { } shared)
        {
            byName.TryAdd(shared[(shared.LastIndexOf('.') + 1)..], shared);
        }

        foreach (var ns in arch.BoundedContextNamespaces)
        {
            byName[arch.ContextName(ns)] = ns;
        }

        return byName;
    }

    /// <summary>The edges 'context :: channel' of the context's Planned [Upstream] declarations.</summary>
    private static HashSet<string> PlannedEdges(DcaArchitecture arch, string contextNamespace) =>
        new(
            arch.NamespaceAttributes<UpstreamAttribute>(contextNamespace)
                .Where(u => u.Status == UpstreamStatus.Planned)
                .SelectMany(u => u.Via.Select(c => u.Context + " :: " + ChannelName(arch, c))),
            StringComparer.Ordinal);

    private static Dictionary<string, string> NamespacesByName(DcaArchitecture arch) =>
        arch.BoundedContextNamespaces.ToDictionary(arch.ContextName, ns => ns, StringComparer.Ordinal);

    /// <summary>All declared upstream edges of a context as "target :: channel" strings.</summary>
    private static HashSet<string> DeclaredEdges(DcaArchitecture arch, string contextNamespace) =>
        new(
            arch.NamespaceAttributes<UpstreamAttribute>(contextNamespace)
                .SelectMany(u => u.Via.Select(c => u.Context + " :: " + ChannelName(arch, c))),
            StringComparer.Ordinal);

    /// <summary>The published-interface namespace segment of a channel (<c>Api</c> / <c>Events</c>), per the layout.</summary>
    private static string ChannelName(DcaArchitecture arch, Consumes channel) =>
        channel == Consumes.Api ? arch.Layout.ApiSegment : arch.Layout.EventsSegment;

    private string OutgoingAdapterNamespace(string contextNamespace) =>
        contextNamespace + "." + Layout.AdapterSegment + "." + Layout.OutgoingSegment;

    private string IncomingAdapterNamespace(string contextNamespace) =>
        contextNamespace + "." + Layout.AdapterSegment + "." + Layout.IncomingSegment;

    private static IEnumerable<IType> TypesBelow(DcaArchitecture arch, string ns) =>
        arch.Types.Where(t => IsBelow(t, ns));

    private static bool IsBelow(IType type, string ns) =>
        type.Namespace is not null && DcaLayout.IsBelow(type.Namespace.FullName, ns);

    /// <summary>True when the type has at least one direct dependency on a type in <paramref name="ns"/> or below.</summary>
    private static bool DependsOnNamespace(IType type, string ns) =>
        type.Dependencies.Any(d =>
            d.Target.Namespace is not null
            && !ReferenceEquals(d.Target, type)
            && DcaLayout.IsBelow(d.Target.Namespace.FullName, ns));

    /// <summary>The mermaid node id of an external system in the generated context map.</summary>
    private static string NormalizedExternalId(string name) =>
        "ext_" + Regex.Replace(name.ToLower(CultureInfo.InvariantCulture), "[^a-z0-9]+", "_");

    /// <summary>Every configured module-declaration attribute type that is in the loaded assemblies.</summary>
    private IReadOnlyList<Type> ModuleDeclarationTypes(DcaArchitecture arch)
    {
        var types = new List<Type>();
        foreach (var name in Layout.FrameworkTypes.ModuleDeclarationAttributeTypes)
        {
            var type = arch.RuntimeTypes().FirstOrDefault(t => t.FullName == name)
                ?? Type.GetType(name, throwOnError: false);
            if (type is not null && typeof(Attribute).IsAssignableFrom(type))
            {
                types.Add(type);
            }
        }

        return types;
    }

    /// <summary>The configured module declarations the context's marker class carries.</summary>
    private static IReadOnlyList<Attribute> ModuleDeclarationsOn(
        DcaArchitecture arch, string contextNamespace, IReadOnlyList<Type> declarations) =>
        arch.RuntimeTypes()
            .Where(t => t.Namespace == contextNamespace)
            .SelectMany(t => declarations.SelectMany(d => t.GetCustomAttributes(d, inherit: false).Cast<Attribute>()))
            .ToList();

    /// <summary>
    /// The AllowedDependencies of the given declarations, read reflectively so the library never
    /// references a module system. A string or a string sequence both count.
    /// </summary>
    private static IEnumerable<string> AllowedDependencies(IEnumerable<Attribute> declarations)
    {
        foreach (var declaration in declarations)
        {
            var value = declaration.GetType().GetProperty("AllowedDependencies")?.GetValue(declaration);
            switch (value)
            {
                case string single when !string.IsNullOrWhiteSpace(single):
                    yield return single;
                    break;
                case IEnumerable<string> many:
                    foreach (var entry in many.Where(e => !string.IsNullOrWhiteSpace(e)))
                    {
                        yield return entry;
                    }

                    break;
            }
        }
    }

    /// <summary>A sorted, bracketed list, so a message is stable between runs.</summary>
    private static string Listed(IEnumerable<string> entries) =>
        "[" + string.Join(", ", entries.OrderBy(e => e, StringComparer.Ordinal)) + "]";

    private static string ShortName(DcaArchitecture arch, string contextNamespace) => arch.ContextName(contextNamespace);
}
