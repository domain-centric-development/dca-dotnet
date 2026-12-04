using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;
using Enum = ArchUnitNET.Domain.Enum;
using Type = System.Type;

namespace DomainCentric.ArchRules.Rules;

/// <summary>
/// DDD tactical patterns (building blocks): Aggregate Roots, Entities, Value Objects, Repositories,
/// Stores and enriched read models.
/// </summary>
/// <remarks>
/// References: Evans, <i>Domain-Driven Design</i> (2003); Vernon, <i>Implementing DDD</i> (2013)
/// — especially the four Rules of Aggregate Design; Millett/Tune, <i>Patterns, Principles, and
/// Practices of DDD</i> (2015).
/// </remarks>
public sealed class TacticalPatternRules : IDcaRuleSet
{

    /// <summary>
    /// Write vocabulary a Store must not declare, compared case-insensitively so that the same six
    /// names are matched in both languages — <c>Save</c> and <c>save</c> are the same name.
    /// </summary>
    private static readonly HashSet<string> RepositoryMethodNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Save", "DeleteById", "Delete",
        "SaveAsync", "DeleteByIdAsync", "DeleteAsync",
    };

    /// <summary>Rule ids of the Java catalog that have no .NET reading (none in this set).</summary>
    public static readonly IReadOnlyDictionary<string, DcaRules.NotApplicableRule> NotApplicable = new Dictionary<string, DcaRules.NotApplicableRule>();

    public TacticalPatternRules(DcaLayout layout)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        Rules = new List<IDcaRule>
        {
            AggregateRootsImplementMarker(layout),
            AggregateRootsHoldNoOutputPorts(),
            AggregateRootsReferenceOtherAggregatesById(),
            EntitiesHaveIdField(),
            EntitiesHaveNoPublicConstructors(),
            DomainModelHasNoPublicSetters(),
            EntitiesReferenceAggregatesById(),
            ValueObjectsContainNoEntities(),
            ValueObjectClassesAreFinal(layout),
            ValueObjectFieldsAreFinal(),
            ValueObjectsHaveNoSetters(),
            ValueObjectsAreRecordsOrHaveAttributeEquality(),
            RepositoryInterfacesExtendMarker(layout),
            RepositoryInterfacesResideInSharedOutputPorts(layout),
            RepositoryImplementationsResideInOutgoingAdapters(layout),
            RepositoriesOnlyForAggregateRoots(),
            RepositoriesReturnNoNonRootEntities(),
            StoreInterfacesExtendStoreMarker(),
            StoreInterfacesResideInSharedOutputPorts(layout),
            StoreImplementationsResideInOutgoingAdapters(layout),
            StoreInterfacesHaveNoRepositorySemantics(),
            AggregateRootsHaveNoPublicConstructors(),
            ValueObjectsHaveNoNeutralFactoryBesideAnOriginFactory(),
            DomainHoldsNoBarePrimitives(),
            OwnedAggregatesAreLoadedThroughTheirOwner(),
            ModelTypesReceiveADomainGatewayOnlyAsAParameter(),
            AggregateRootsLiveInAPackageOfTheirOwn(),
            EntitiesLiveInThePackageOfTheirAggregate(),
            AggregatePackagesDoNotUseEachOther(),
            ModelPackageDependsOnNoSubPackage(),
            DomainEventsLiveWithTheAggregateThatRaisesThem(),
            SpecificationsLiveWithTheAggregateTheyTest(),
            FactoriesLiveWithTheAggregateTheyBuild(),
            AggregateRootsAreCarriedByTheirRepositoryOnly(),
        }.AsReadOnly();
    }

    public string Name => "tactical";

    public IReadOnlyList<IDcaRule> Rules { get; }

    /// <summary>The layout this rule set was built for.</summary>
    public DcaLayout Layout { get; }

    // ---------------------------------------------------------------------------------------------
    // Aggregate Root pattern
    // ---------------------------------------------------------------------------------------------

    public static IDcaRule AggregateRootsImplementMarker(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-001",
            "Aggregate Roots must implement IAggregateRoot",
            "Classes named *AggregateRoot must implement the IAggregateRoot interface (DDD pattern)",
            arch => SelectionArchRule.ForEach(
                "types in the domain model named *AggregateRoot should implement IAggregateRoot",
                () => NonInterfaceTypes(arch).Where(type => type.Name.EndsWith(arch.Layout.AggregateRootSuffix, StringComparison.Ordinal)
                    && type.Name != arch.Layout.AggregateRootSuffix
                    && arch.InDomainModel(type)),
                type => IsRole(arch, type, nameof(DcaMarkers.AggregateRoot))
                    ? []
                    : [$"{type.FullName} is named *AggregateRoot but does not implement {nameof(IAggregateRoot)}"]))
            .Selecting(
                "Non-interface types - classes, structs and enums - in <module>.Domain.Model of "
                + "every module root whose name ends with AggregateRoot; the type named exactly "
                + "AggregateRoot is excluded.")
            .Checking(
                "The type implements the IAggregateRoot marker. Only the name suffix triggers "
                + "selection - an aggregate root not named *AggregateRoot is never reported, "
                + "and an empty selection passes.");

    public static IDcaRule AggregateRootsHoldNoOutputPorts() =>
        DcaRule.Check(
            "DCA-TAC-002",
            "Aggregate Roots must not hold references to Repositories or other Output Ports",
            "Aggregates are persistence-ignorant: use cases retrieve facts; external calculations belong"
            + " in domain services over supplied snapshots. Review callback parameters manually; this field check cannot prove semantic responsibility",
            arch =>
            {
                var violations = new List<string>();
                foreach (var aggregate in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.AggregateRoot)))
                {
                    foreach (var member in DataMembers(arch, aggregate))
                    {
                        var fieldType = member.Type;
                        if (IsRole(arch, fieldType, nameof(DcaMarkers.Repository)) || IsRole(arch, fieldType, nameof(DcaMarkers.OutputPort)))
                        {
                            violations.Add($"{FieldDescription(aggregate, member)} which is a repository/output port");
                        }
                    }
                }

                DcaRule.Fail(
                    "Aggregates must not have injected repositories or output ports; pass facts instead.",
                    violations);
            })
            .Selecting(
                "Non-interface types below the root namespace assignable to IAggregateRoot, "
                + "abstract ones included.")
            .Checking(
                "No field or property of the type - inherited and static ones included, a static port "
                + "breaks persistence ignorance just the same; record plumbing skipped - has a type "
                + "assignable to IRepository or to any "
                + "other IOutputPort. Only the member's own type is inspected; a port hidden in "
                + "a generic type argument is not seen. A port passed as a method parameter is "
                + "not a member and passes.");

    public static IDcaRule AggregateRootsReferenceOtherAggregatesById() =>
        DcaRule.Check(
            "DCA-TAC-003",
            "Aggregate Roots must not have fields with other Aggregate Root types",
            "Vernon's Aggregate Design Rule #3: reference other Aggregates by identity to keep"
            + " aggregate boundaries and transactional consistency intact",
            arch =>
            {
                var violations = new List<string>();
                foreach (var aggregate in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.AggregateRoot)))
                {
                    foreach (var member in InstanceDataMembers(arch, aggregate))
                    {
                        if (IsConcreteAggregateRoot(arch, member.Type))
                        {
                            violations.Add($"{FieldDescription(aggregate, member)} which is another aggregate root");
                        }

                        foreach (var element in member.ElementTypes)
                        {
                            if (IsConcreteAggregateRoot(arch, element))
                            {
                                violations.Add($"{ContainsDescription(aggregate, member, element)} which is an aggregate root");
                            }
                        }
                    }
                }

                DcaRule.Fail("Aggregates must reference other aggregates by ID only (Vernon's Rule #3).", violations);
            })
            .Selecting(
                "Non-interface types below the root namespace assignable to IAggregateRoot, "
                + "abstract ones included.")
            .Checking(
            "No instance field or property - inherited ones included, static ones excluded - involves IAggregateRoot through its type, arrays or nested generic arguments. Same-type references and interfaces extending the marker are included. Interfaces that do not extend the marker are invisible; references by id are valid.");

    // ---------------------------------------------------------------------------------------------
    // Entity pattern
    // ---------------------------------------------------------------------------------------------

    public static IDcaRule EntitiesHaveIdField() =>
        DcaRule.Check(
            "DCA-TAC-004",
            "Entities must have an ID field",
            "An Entity is defined by its identity, which is a value object implementing the IId marker",
            arch =>
            {
                var violations = new List<string>();
                foreach (var entity in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Entity)))
                {
                    if (entity is Class { IsAbstract: true })
                    {
                        continue;
                    }

                    var hasIdMember = DataMembers(arch, entity).Any(m => IsRole(arch, m.Type, nameof(DcaMarkers.Id)))
                        || RuntimeDataMemberTypes(arch, entity).Any(t => arch.Layout.Markers.Is(nameof(DcaMarkers.Id), t));
                    if (!hasIdMember)
                    {
                        violations.Add($"{entity.FullName} has no field or property whose type implements {nameof(IId)}");
                    }
                }

                DcaRule.Fail("Entities must have an identity field typed as an IId value object (DDD pattern).", violations);
            })
            .Selecting(
                "Non-interface, non-abstract types below the root namespace assignable to "
                + "IEntity - aggregate roots included, since IAggregateRoot extends IEntity.")
            .Checking(
                "At least one field or property - inherited ones included, private fields of "
                + "base classes seen through reflection - has a type assignable to the IId "
                + "marker. A string or Guid identity does not count, and the member's name "
                + "plays no role.");

    public static IDcaRule EntitiesHaveNoPublicConstructors() =>
        DcaRule.Check(
            "DCA-TAC-005",
            "Entities must not be instantiated directly from outside the aggregate",
            "Entities are created through their aggregate root so that the root can enforce its invariants",
            arch =>
            {
                var violations = new List<string>();
                var entities = NonRootEntities(arch).Select(e => arch.RuntimeType(e)).Where(t => t is not null).ToHashSet();
                foreach (var caller in arch.Types.Where(t => !t.IsCompilerGenerated))
                {
                    var runtime = arch.RuntimeType(caller);
                    if (runtime is null)
                    {
                        continue;
                    }

                    foreach (var target in new IntraClassCalls(runtime).Units.SelectMany(IntraClassCalls.IlCalls)
                        .OfType<ConstructorInfo>().Where(c => entities.Contains(c.DeclaringType)).Distinct())
                    {
                        var entity = target.DeclaringType!;
                        var root = arch.ModuleRootOf(entity.Namespace ?? "");
                        var domain = root + "." + arch.Layout.DomainSegment;
                        var ns = runtime.Namespace ?? "";
                        var sameDomain = root is not null && root == arch.ModuleRootOf(ns)
                            && (ns == domain || ns.StartsWith(domain + ".", StringComparison.Ordinal));
                        var role = arch.Layout.Markers.Is(nameof(DcaMarkers.AggregateRoot), runtime)
                            || arch.Layout.Markers.Is(nameof(DcaMarkers.Entity), runtime)
                            || arch.Layout.Markers.Is(nameof(DcaMarkers.Factory), runtime);
                        if (runtime != entity && !(sameDomain && role))
                        {
                            violations.Add($"{runtime.FullName} constructs entity {entity.FullName} outside its domain construction boundary");
                        }
                    }
                }
                DcaRule.Fail("Entities are constructed by their own domain aggregate, entity or factory.", violations);
            })
            .Selecting("Constructor calls to non-root IEntity types, records and structs included.")
            .Checking("The caller is the entity itself or an IAggregateRoot, IEntity or IFactory in the same context domain layer. Same aggregate ownership is not decidable: another aggregate in that context passes and needs review. Reconstitution goes through an aggregate or factory; reflection is not inspected.");

    public static IDcaRule DomainModelHasNoPublicSetters() =>
        DcaRule.Check(
            "DCA-TAC-006",
            "Domain model classes must not have public setter methods",
            "Behavior-rich domain models change state through intention-revealing methods from the"
            + " ubiquitous language, never through public property setters",
            arch =>
            {
                var violations = new List<string>();
                foreach (var domainClass in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Entity)))
                {
                    foreach (var setter in Setters(domainClass, publicOnly: true))
                    {
                        violations.Add($"{domainClass.FullName} has public setter '{setter}'");
                    }
                }

                DcaRule.Fail(
                    "Domain model classes must not expose public setters - use intention-revealing methods from the ubiquitous language.",
                    violations);
            })
            .Selecting(
                "Non-interface types below the root namespace assignable to IEntity - "
                + "aggregate roots included.")
            .Checking(
                "No member - inherited ones included - is a public setter: a property with a "
                + "public, writable set accessor (an init accessor does not count), or a public "
                + "method named Set followed by an upper-case letter with exactly one parameter "
                + "and return type void. A non-public setter, a fluent setter returning the "
                + "instance, or a Set-prefixed method with zero or two parameters does not "
                + "count.");

    public static IDcaRule EntitiesReferenceAggregatesById() =>
        DcaRule.Check(
            "DCA-TAC-007",
            "Entities must not have fields with Aggregate Root types",
            "An entity inside an aggregate references other aggregates by identity only, otherwise the aggregate boundary leaks",
            arch =>
            {
                var violations = new List<string>();
                foreach (var entity in NonRootEntities(arch))
                {
                    foreach (var member in InstanceDataMembers(arch, entity))
                    {
                        if (IsConcreteAggregateRoot(arch, member.Type))
                        {
                            violations.Add($"{FieldDescription(entity, member)} which is an aggregate root");
                        }

                        foreach (var element in member.ElementTypes)
                        {
                            if (IsConcreteAggregateRoot(arch, element))
                            {
                                violations.Add($"{ContainsDescription(entity, member, element)} which is an aggregate root");
                            }
                        }
                    }
                }

                DcaRule.Fail("Entities must not contain references to aggregate roots (reference by ID only).", violations);
            })
            .Selecting(
                "Non-interface types below the root namespace assignable to IEntity but not "
                + "to IAggregateRoot; records, structs and abstract classes included.")
            .Checking(
            "No instance state, including inherited state, arrays and nested generic arguments, involves IAggregateRoot. Same-type references and interfaces extending the marker are included. Interfaces that do not extend the marker are invisible; references by id are valid.");

    // ---------------------------------------------------------------------------------------------
    // Value Object pattern
    // ---------------------------------------------------------------------------------------------

    public static IDcaRule ValueObjectsContainNoEntities() =>
        DcaRule.Check(
            "DCA-TAC-008",
            "Value Objects must not contain Aggregate Roots or Entities",
            "A Value Object is defined by its attributes; holding an object with identity would give it a lifecycle it must not have",
            arch =>
            {
                var violations = new List<string>();
                foreach (var valueObject in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Value)))
                {
                    foreach (var member in InstanceDataMembers(arch, valueObject))
                    {
                        if (IsConcreteAggregateRoot(arch, member.Type))
                        {
                            violations.Add($"{FieldDescription(valueObject, member)} which is an aggregate root");
                        }

                        if (IsConcreteNonRootEntity(arch, member.Type))
                        {
                            violations.Add($"{FieldDescription(valueObject, member)} which is an entity");
                        }

                        foreach (var element in member.ElementTypes)
                        {
                            if (IsConcreteAggregateRoot(arch, element))
                            {
                                violations.Add($"{ContainsDescription(valueObject, member, element)} which is an aggregate root");
                            }

                            if (IsConcreteNonRootEntity(arch, element))
                            {
                                violations.Add($"{ContainsDescription(valueObject, member, element)} which is an entity");
                            }
                        }
                    }
                }

                DcaRule.Fail("Value Objects must only contain other Value Objects or primitives (Vernon's DDD).", violations);
            })
            .Selecting(
                "Non-interface types below the root namespace assignable to IValue - records, "
                + "structs, enums and hand-written classes alike.")
            .Checking(
            "No instance state, including inherited state, arrays and nested generic arguments, involves IAggregateRoot or IEntity. Same-type references and interfaces extending the marker are included. Interfaces that do not extend the marker are invisible; references by id are valid.");

    public static IDcaRule ValueObjectClassesAreFinal(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-009",
            "Value Object classes should be sealed (immutability)",
            "Value objects should be immutable and not extensible - Vernon's DDD recommendation;"
            + " .NET: a sealed class, a sealed record, or a struct",
            arch => SelectionArchRule.ForEach(
                "value object classes and records in the domain model should be sealed",
                () => arch.Classes.Where(valueObject => !valueObject.IsCompilerGenerated
                    && arch.InDomainModel(valueObject)
                    && IsRole(arch, valueObject, nameof(DcaMarkers.Value))),
                valueObject => valueObject.IsSealed != true && valueObject.IsAbstract != true
                    ? [$"{valueObject.FullName} is a Value Object {(valueObject.IsRecord == true ? "record" : "class")} that is not sealed"]
                    : []))
            .Selecting(
                "Classes - record classes included, structs and enums not - in "
                + "<module>.Domain.Model of every module root that are assignable to IValue; "
                + "compiler-generated classes excluded.")
            .Checking(
                "The class is sealed or abstract. A non-sealed record class is reported like "
                + "a non-sealed class; structs and enums are never selected and so always pass, "
                + "as does a value object outside <module>.Domain.Model. An empty selection passes.");

    public static IDcaRule ValueObjectFieldsAreFinal() =>
        DcaRule.Check(
            "DCA-TAC-010",
            "Value Object fields must be readonly (shallow immutability)",
            "Records have implicitly init-only state and enums are immutable by design; a hand-written"
            + " value class must make every instance field readonly and every property get-only or init-only itself",
            arch =>
            {
                var violations = new List<string>();
                foreach (var valueObject in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Value)))
                {
                    if (valueObject is Enum)
                    {
                        continue;
                    }

                    foreach (var field in AllMembers(valueObject).OfType<FieldMember>())
                    {
                        if (field.IsCompilerGenerated || field.IsStatic == true)
                        {
                            continue;
                        }

                        if (field.Writability != Writability.ReadOnly)
                        {
                            violations.Add($"{valueObject.FullName} has non-readonly field '{field.Name}'");
                        }
                    }

                    foreach (var property in AllMembers(valueObject).OfType<PropertyMember>())
                    {
                        if (property.IsCompilerGenerated || property.IsStatic == true || property.Setter is null)
                        {
                            continue;
                        }

                        if (property.Writability == Writability.Writable)
                        {
                            violations.Add($"{valueObject.FullName} has writable property '{property.Name}'");
                        }
                    }
                }

                DcaRule.Fail("Value Object fields must be readonly for shallow immutability (Vernon's DDD).", violations);
            })
            .Selecting("Classes, record classes and structs below the root namespace assignable to IValue; enums excluded.")
        .Checking(
            "Instance fields, inherited ones included, are readonly; auto-property backing fields are inspected through their get-only or init-only property. Static state, referenced objects and collection contents are not inspected.");

    public static IDcaRule ValueObjectsHaveNoSetters() =>
        DcaRule.Check(
            "DCA-TAC-011",
            "Value Objects must not have setter methods",
            "Value Objects are immutable; state changes produce a new instance instead of mutating",
            arch =>
            {
                var violations = new List<string>();
                foreach (var valueObject in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Value)))
                {
                    foreach (var setter in Setters(valueObject, publicOnly: false))
                    {
                        violations.Add($"{valueObject.FullName} has setter '{setter}'");
                    }
                }

                DcaRule.Fail("Value Objects must be immutable and should not have setter methods.", violations);
            })
            .Selecting(
                "Non-interface types below the root namespace assignable to IValue - records, "
                + "structs and enums included.")
            .Checking(
                "No member - inherited ones included - is a setter, regardless of visibility: "
                + "a property with a writable (non-init) set accessor, or a method named Set "
                + "followed by an upper-case letter with exactly one parameter and return type "
                + "void. A wither that returns a new instance is not a setter; a record's "
                + "init-only properties pass.");

    public static IDcaRule ValueObjectsAreRecordsOrHaveAttributeEquality() =>
        DcaRule.Check(
            "DCA-TAC-012",
            "Value Objects must be records or immutable classes with attribute equality",
            "A record grants attribute-based equality for free; a hand-written Value Object class must"
            + " override Equals and GetHashCode itself to compare by its attributes",
            arch =>
            {
                var violations = new List<string>();
                foreach (var valueObject in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Value)))
                {
                    if (IsRecord(valueObject) || valueObject is Enum)
                    {
                        continue;
                    }

                    var runtime = arch.RuntimeType(valueObject);
                    var overridesEquality = runtime is not null
                        && OverridesOwn(runtime, nameof(Equals), typeof(object))
                        && OverridesOwn(runtime, nameof(GetHashCode));
                    if (!overridesEquality)
                    {
                        violations.Add($"{valueObject.FullName} is a non-record Value Object without its own Equals/GetHashCode");
                    }
                }

                DcaRule.Fail(
                    "Value Objects are records by preference; an immutable class is allowed, but it must implement attribute equality itself.",
                    violations);
            })
            .Selecting("Non-interface types below the root namespace assignable to IValue; enums excluded.")
        .Checking(
            "The runtime type or a base other than object or ValueType overrides Equals(object) and GetHashCode(). Record-generated equality counts; plain structs must supply both overrides.");

    // ---------------------------------------------------------------------------------------------
    // Repository pattern
    // ---------------------------------------------------------------------------------------------

    public static IDcaRule RepositoryInterfacesExtendMarker(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-013",
            "Repository Interfaces should extend the IRepository Marker Interface",
            "Repository interfaces should extend the IRepository marker interface",
            arch => SelectionArchRule.ForEach(
                "interfaces in the application layer named *Repository should extend IRepository",
                () => arch.Interfaces.Where(candidate => arch.InApplication(candidate)
                    && HasSuffixButIsNotMarker(candidate, arch.Layout.RepositorySuffix)),
                candidate => IsRole(arch, candidate, nameof(DcaMarkers.Repository))
                    ? []
                    : [$"{candidate.FullName} is named *Repository but does not extend {nameof(IRepository)}"]))
            .Selecting(
                "Interfaces in <module>.Application of every module root whose name ends with "
                + "Repository; interfaces named exactly Repository or IRepository excluded.")
            .Checking(
                "The interface is assignable to the IRepository marker. A *Repository "
                + "interface elsewhere is not selected; an empty selection passes.");

    public static IDcaRule RepositoryInterfacesResideInSharedOutputPorts(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-014",
            "Repository interfaces must reside in the application layer (local to a use case or shared)",
            "Repository interfaces are output ports in the application layer (Hexagonal Architecture)",
            arch => NamespaceRule(arch, RepositoryInterfaces, arch.InApplication, "repository interfaces should reside in an application namespace of their module"))
            .Selecting(
                "Interfaces below the root namespace assignable to IRepository, whatever "
                + "their name; an interface named exactly Repository excluded.")
            .Checking(
                "The interface resides in <module>.Application of some module root, the "
                + "shared kernel's included. Implementations are not selected; an empty "
                + "selection passes.");

    public static IDcaRule RepositoryImplementationsResideInOutgoingAdapters(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-015",
            "Repository Implementations must reside in the Adapter.Outgoing namespace",
            "Repository implementations are outgoing adapters in bounded contexts",
            arch => NamespaceRule(
                arch,
                a => ConcreteTypesAssignableTo(a, nameof(DcaMarkers.Repository)),
                arch.InOutgoingAdapter,
                "repository implementations should reside in the outgoing adapter namespace"))
            .Selecting(
                "Non-interface types below the root namespace assignable to IRepository, "
                + "abstract base classes included.")
            .Checking(
                "The type resides in <module>.Adapter.Outgoing of some module root. An "
                + "implementation anywhere else below the root - a test double, say - is "
                + "reported; an empty selection passes. An implementation that carries the "
                + "repository role and is also named *Repository is reported by DCA-HEX-008 as well: "
                + "that rule finds unmarked implementations by name, and the two populations overlap "
                + "where a project does both.");

    public static IDcaRule RepositoriesOnlyForAggregateRoots() =>
        DcaRule.Check(
            "DCA-TAC-016",
            "Repositories must only exist for Aggregate Roots",
            "A repository is the collection of one aggregate type; a repository for an entity would"
            + " let callers bypass the root that guards the aggregate's invariants",
            arch =>
            {
                var violations = new List<string>();
                foreach (var repository in RepositoryInterfaces(arch))
                {
                    var repoName = repository.Name.StartsWith("I", StringComparison.Ordinal) && repository.Name.Length > 1 && char.IsUpper(repository.Name[1])
                        ? repository.Name.Substring(1)
                        : repository.Name;
                    if (!repoName.EndsWith(arch.Layout.RepositorySuffix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var binding = BoundAggregateArgument(arch, repository);
                    if (binding is { } bound)
                    {
                        if (bound.IsGenericParameter)
                        {
                            // A generic intermediate port binds no aggregate of its own.
                            continue;
                        }

                        var boundType = arch.Types.FirstOrDefault(t => t.FullName == bound.FullName);
                        if (boundType is null || !IsRole(arch, boundType, nameof(DcaMarkers.AggregateRoot)))
                        {
                            violations.Add($"{repository.FullName} binds {bound.FullName} which does not implement {nameof(IAggregateRoot)}");
                        }
                        else if (repoName != bound.Name + arch.Layout.RepositorySuffix)
                        {
                            violations.Add(
                                $"{repository.FullName} binds {bound.FullName} but is named {repoName}"
                                + $" - name it {bound.Name}{arch.Layout.RepositorySuffix}");
                        }

                        continue;
                    }

                    var aggregateName = repoName.Substring(0, repoName.Length - arch.Layout.RepositorySuffix.Length);
                    var context = arch.RootContextNamespace(NamespaceOf(repository));
                    var candidates = NonInterfaceTypes(arch)
                        .Where(c => c.Name == aggregateName)
                        .Where(c => context is null || context == arch.RootContextNamespace(NamespaceOf(c)))
                        .ToList();
                    if (candidates.Count == 0)
                    {
                        violations.Add(
                            $"{repository.FullName} refers to '{aggregateName}' which cannot be resolved in its bounded context"
                            + $" ({context ?? "outside root namespace"}) - name the repository after the aggregate root it manages");
                        continue;
                    }

                    foreach (var candidate in candidates)
                    {
                        if (!IsRole(arch, candidate, nameof(DcaMarkers.AggregateRoot)))
                        {
                            violations.Add($"{repository.FullName} exists for {candidate.FullName} which does not implement {nameof(IAggregateRoot)}");
                        }
                    }
                }

                DcaRule.Fail(
                    "Repositories should only exist for Aggregate Roots, not for Entities (DDD pattern).",
                    violations,
                    "name the repository after the aggregate root it binds");
            })
            .Selecting(
                "Interfaces below the root namespace assignable to IRepository whose name "
                + "ends with Repository; an interface named exactly Repository excluded.")
            .Checking(
                "The aggregate is read from the type argument the interface binds: the first argument "
                + "of the generic repository role it implements. That type must be assignable to "
                + "IAggregateRoot, and the interface's name - minus a leading I followed by an "
                + "upper-case letter - must be that type's name plus 'Repository', so a repository "
                + "bound to one aggregate and named after another is reported. An unresolved type "
                + "argument is skipped: a generic intermediate port such as "
                + "IAuditedRepository<TAggregate, TId> binds no aggregate of its own. When the role is "
                + "not generic, is used raw, or the runtime type cannot be resolved, the aggregate is "
                + "resolved by name instead: among all non-interface types below the root with the "
                + "interface's name minus 'Repository' and in the same context - the nearest enclosing "
                + "namespace carrying a [BoundedContext] or [SharedKernel] marker class, falling back "
                + "to the first segment below the root namespace - at least one must exist and every "
                + "one must be assignable to IAggregateRoot. The interface's methods play no role.");

    public static IDcaRule RepositoriesReturnNoNonRootEntities() =>
        DcaRule.Check(
            "DCA-TAC-017",
            "Repository methods must not return non-root Entities",
            "A caller receiving an Entity that is not an Aggregate Root could mutate part of an"
            + " aggregate without passing its root, so the root's invariants would never run",
            arch =>
            {
                var violations = new List<string>();
                foreach (var repository in RepositoryInterfaces(arch))
                {
                    foreach (var method in repository.GetMethodMembers().Where(m => m.MethodForm == MethodForm.Normal))
                    {
                        foreach (var type in TypesInvolvedIn(method.ReturnTypeInstance))
                        {
                            if (IsConcreteNonRootEntity(arch, type) || (IsRole(arch, type, nameof(DcaMarkers.Entity)) && !IsRole(arch, type, nameof(DcaMarkers.AggregateRoot))))
                            {
                                violations.Add($"{repository.FullName}.{SimpleName(method)} exposes {type.FullName}, an Entity that is not an Aggregate Root");
                            }
                        }
                    }
                }

                DcaRule.Fail(
                    "Repository methods must not expose an Entity that is not an Aggregate Root: a caller could mutate part of an aggregate without passing its root (DDD pattern).",
                    violations);
            })
            .Selecting(
                "Interfaces below the root namespace assignable to IRepository; an interface "
                + "named exactly Repository excluded.")
            .Checking(
                "No return type of a method declared on the interface itself - walked through "
                + "generic type arguments, so Task<T?>, IReadOnlyList<T> and "
                + "IAsyncEnumerable<T> are seen through - involves a type assignable to IEntity "
                + "that is not also assignable to IAggregateRoot. Inherited methods, property "
                + "accessors and parameter types are not inspected.");

    // ---------------------------------------------------------------------------------------------
    // Store pattern (Repository's sibling for non-aggregate operational data)
    // ---------------------------------------------------------------------------------------------

    public static IDcaRule StoreInterfacesExtendStoreMarker() =>
        DcaRule.Of(
            "DCA-TAC-018",
            "Store interfaces must extend the IStore marker, not IRepository",
            "Stores extend the IStore marker; IRepository is reserved for Aggregate Roots",
            arch => SelectionArchRule.ForEach(
                "interfaces named *Store outside adapters and infrastructure should extend IStore and not IRepository",
                () => arch.Interfaces.Where(candidate => HasSuffixButIsNotMarker(candidate, arch.Layout.StoreSuffix)
                    && candidate.FullName != arch.Layout.Markers.Store
                    && !arch.InAdapter(candidate)
                    && !arch.InInfrastructure(candidate)),
                candidate =>
                {
                    var violations = new List<string>();
                    if (!IsRole(arch, candidate, nameof(DcaMarkers.Store)))
                    {
                        violations.Add($"{candidate.FullName} is named *Store but does not extend {nameof(IStore)}");
                    }

                    if (IsRole(arch, candidate, nameof(DcaMarkers.Repository)))
                    {
                        violations.Add($"{candidate.FullName} is named *Store but extends {nameof(IRepository)}");
                    }

                    return violations;
                }))
            .Selecting(
                "Interfaces below the root namespace whose name ends with Store, those named exactly Store or"
                + " IStore and the type the Store role names excluded, outside every adapter and"
                + " infrastructure namespace - an interface there is an adapter's own abstraction, never a"
                + " port.")
            .Checking(
                "The interface is assignable to the IStore marker and not assignable to "
                + "IRepository; both must hold, and each failing alone is reported. An "
                + "interface not named *Store is never reported; an empty selection passes.");

    public static IDcaRule StoreInterfacesResideInSharedOutputPorts(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-019",
            "Store interfaces must reside in the application layer (local to a use case or shared)",
            "Store interfaces are output ports in the application layer (Hexagonal Architecture)",
            arch => NamespaceRule(arch, StoreInterfaces, arch.InApplication, "store interfaces should reside in an application namespace of their module"))
            .Selecting(
                "Interfaces below the root namespace assignable to IStore, whatever their "
                + "name; an interface named exactly Store excluded.")
            .Checking(
                "The interface resides in <module>.Application of some module root, the "
                + "shared kernel's included. Implementations are not selected; an empty "
                + "selection passes.");

    public static IDcaRule StoreImplementationsResideInOutgoingAdapters(DcaLayout layout) =>
        DcaRule.Of(
            "DCA-TAC-020",
            "Store implementations must reside in the Adapter.Outgoing namespace",
            "Store implementations are outgoing adapters in bounded contexts",
            arch => NamespaceRule(
                arch,
                a => ConcreteTypesAssignableTo(a, nameof(DcaMarkers.Store)),
                arch.InOutgoingAdapter,
                "store implementations should reside in the outgoing adapter namespace"))
            .Selecting(
                "Non-interface types below the root namespace assignable to IStore, abstract "
                + "base classes included.")
            .Checking(
                "The type resides in <module>.Adapter.Outgoing of some module root; an empty "
                + "selection passes.");

    public static IDcaRule StoreInterfacesHaveNoRepositorySemantics() =>
        DcaRule.Check(
            "DCA-TAC-021",
            "Store interfaces must not declare Save or Delete methods",
            "Save/Delete are Repository semantics; a Store that has them is a Repository wearing the"
            + " wrong name, and the stored object should then be an Aggregate Root",
            arch =>
            {
                var violations = new List<string>();
                foreach (var store in StoreInterfaces(arch))
                {
                    foreach (var method in store.GetMethodMembers().Where(m => m.MethodForm == MethodForm.Normal))
                    {
                        var methodName = SimpleName(method);
                        if (RepositoryMethodNames.Contains(methodName))
                        {
                            violations.Add($"{store.FullName}.{methodName}() - Repository semantics on a Store");
                        }
                    }
                }

                DcaRule.Fail(
                    "Store interfaces use Record/Count/Exists semantics, not Save/Delete.",
                    violations,
                    "rename to *Repository if the stored object is an Aggregate Root, otherwise rename the methods to RecordAsync(...), CountAsync(...), ExistsAsync(...).");
            })
            .Selecting(
                "Interfaces below the root namespace assignable to IStore; an interface named "
                + "exactly Store excluded.")
            .Checking(
                "No method declared on the interface itself is named Save, DeleteById, Delete "
                + "or one of their asynchronous forms SaveAsync, DeleteByIdAsync, DeleteAsync - "
                + "matched by name alone, parameters and return type disregarded and case "
                + "ignored, so both languages match the same six names. Inherited methods are not "
                + "inspected, and no particular vocabulary (Record, Count, Exists) is required. "
                + "The six names are fixed and are not part of the marker roles: a vocabulary that "
                + "writes under another name is selected and then found to declare no write.");

    /// <summary>
    /// DCA-TAC-023. The aggregate's sibling of DCA-TAC-005: an entity is guarded by its root, the root guards
    /// itself by naming the ways it comes into being.
    /// </summary>
    public static IDcaRule AggregateRootsHaveNoPublicConstructors() =>
        DcaRule.Check(
            "DCA-TAC-023",
            "Aggregate Roots must not declare public constructors",
            "An aggregate comes into being in two ways - created as a business fact or reconstituted"
                + " from storage - and each is a named factory method. A public constructor is a"
                + " third, unnamed way that skips the creation invariants and the event creation"
                + " raises",
            arch =>
            {
                var violations = new List<string>();
                foreach (var root in AggregateRootClasses(arch))
                {
                    foreach (var constructor in PublicInstanceConstructors(arch, root))
                    {
                        violations.Add($"{root.FullName} declares public constructor {constructor}");
                    }
                }

                DcaRule.Fail(
                    "Aggregate Roots are created and reconstituted through named factory methods.",
                    violations,
                    "make the constructor private and add a static Create(...) for a new aggregate and a"
                        + " static Reconstitute(...) for the outgoing adapter that loads one.");
            })
            .Selecting(
                "Concrete, non-record classes below the root namespace assignable to IAggregateRoot."
                + " Abstract base classes are not selected - their constructors are reachable only from a"
                + " subclass. Records are not selected: a positional record's primary constructor is public"
                + " by the language, so a record root guards its invariants in that constructor instead."
                + " Structs are not selected either - a struct's parameterless constructor is always public.")
            .Checking(
                "No instance constructor declared by the class itself is public. Private, internal,"
                + " protected and private protected constructors pass - a persistence framework that needs"
                + " a parameterless constructor gets a non-public one. Static constructors are not"
                + " constructors in this sense. Who calls the factory methods is not checked. An empty"
                + " selection passes.");

    /// <summary>
    /// DCA-TAC-024 (experimental). One factory per origin: a neutral <c>Of</c> beside an origin factory that takes
    /// the same parameters leaves the caller to guess which checks run. Two named origin factories with equal
    /// parameters - from input, from storage - are the recommended shape and pass.
    /// </summary>
    public static IDcaRule ValueObjectsHaveNoNeutralFactoryBesideAnOriginFactory() =>
        DcaRule.Check(
            "DCA-TAC-024",
            "Value Objects must not declare a neutral factory beside an origin factory with the same parameters",
            "A value built from input and a value rebuilt from storage are two origins with different checks,"
                + " and each has its own named factory. A neutral factory beside them that takes the same"
                + " parameters leaves the caller to guess which checks run; a value with one origin keeps its"
                + " one factory",
            arch =>
            {
                var violations = new List<string>();
                foreach (var value in ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Value))
                    .Where(t => ResidesInAny(t, DcaLayout.Below(arch.Layout.RootNamespace)))
                    .OrderBy(t => t.FullName, StringComparer.Ordinal))
                {
                    var runtime = arch.RuntimeType(value);
                    if (runtime is null || runtime.IsAbstract)
                    {
                        continue;
                    }

                    var factories = runtime
                        .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                        .Where(m => !m.IsSpecialName && !m.IsGenericMethodDefinition && m.ReturnType == runtime)
                        .ToList();
                    foreach (var neutral in factories.Where(m => m.Name == NeutralFactoryName))
                    {
                        var signature = Signature(neutral);
                        var beside = factories
                            .Where(m => m.Name != NeutralFactoryName && Signature(m) == signature)
                            .Select(m => m.Name)
                            .OrderBy(n => n, StringComparer.Ordinal)
                            .ToList();
                        if (beside.Count > 0)
                        {
                            violations.Add($"{value.FullName} declares the neutral factory {NeutralFactoryName}({signature})"
                                + $" beside {string.Join(", ", beside)} with the same parameters");
                        }
                    }
                }

                DcaRule.Fail(
                    "Value Objects must not declare a neutral factory beside an origin factory with the same parameters",
                    violations,
                    "remove the neutral factory and let each caller name the origin - the factory that validates input or the one that takes a stored value as given");
            })
            .Experimental()
            .Selecting(
                "Concrete classes, records and structs below the root namespace assignable to IValue, with"
                + " their runtime type in the loaded assemblies.")
            .Checking(
                "No public static method named Of, declared by the type itself and returning exactly that"
                + " type, sits beside another such method that takes the same parameter types in the same"
                + " sequence. Two named factories with equal parameters (FromInput, FromStored) pass, and so"
                + " does an Of that is the only factory for its parameters. Operators, generic methods,"
                + " inherited methods and factories that return a wrapper (a nullable struct, a task, a"
                + " result type) are not counted - a nullable reference return is the type itself and"
                + " counts; constructors are not factories in this sense. An empty selection passes.");

    /// <summary>The types a domain wraps in a value object instead of holding them bare.</summary>
    private static readonly HashSet<Type> BareTypes = new()
    {
        typeof(string), typeof(bool), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int),
        typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(char),
        typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly), typeof(Guid),
    };

    /// <summary>The pairs of member names that say one fact and its negation, beside X with NotX, NoX, NonX or UnX.</summary>
    private static readonly (string, string)[] NegationPairs =
    {
        ("yes", "no"), ("true", "false"), ("on", "off"), ("present", "absent"), ("enabled", "disabled"),
    };

    /// <summary>
    /// The two members of an enum that name one fact and its negation (<c>Present/Absent</c>), or <c>null</c> - compared
    /// ignoring case and underscores.
    /// </summary>
    private static string? NegationPair(Type enumType)
    {
        var names = enumType.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => f.Name).ToArray();
        if (names.Length != 2)
        {
            return null;
        }

        static string Plain(string name) => name.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();
        var (a, b) = (Plain(names[0]), Plain(names[1]));
        bool Negates(string fact, string other) =>
            new[] { "not", "no", "non", "un" }.Any(prefix => other == prefix + fact);
        return NegationPairs.Any(p => (a, b) == p || (b, a) == p) || (a.Length > 0 && Negates(a, b)) || (b.Length > 0 && Negates(b, a))
            ? $"{names[0]}/{names[1]}"
            : null;
    }

    /// <summary>The methods every type has from the platform, and the ones a record declares for itself.</summary>
    private static readonly HashSet<string> PlatformMethods = new(StringComparer.Ordinal)
    {
        "Equals", "GetHashCode", "ToString", "CompareTo", "Deconstruct", "PrintMembers", "<Clone>$",
    };

    /// <summary>
    /// DCA-TAC-025 (experimental). A string, a number or a moment that means something in the domain carries its rules
    /// in a value object of its own - a postal code, a quantity, a moment. Held bare, its rules are repeated wherever it
    /// is used, or nowhere. A single yes/no fact is the exception: the domain type keeps it in a bool field or a bool
    /// property only it sets, is told to change it and answers it; only a bool parameter - a flag argument - is
    /// reported. The factory that rebuilds a stored object hands that fact back to it and may take the bool. Read by
    /// reflection over the declared members.
    /// </summary>
    public static IDcaRule DomainHoldsNoBarePrimitives() =>
        DcaRule.Check(
            "DCA-TAC-025",
            "Domain types must not hold bare primitives, strings or time types; a boolean only as a field or a predicate",
            "A value with rules of its own - a postal code, a quantity, a moment, an identifier - is a value object;"
                + " held as a bare string, int, DateTimeOffset or Guid its validation is repeated at every use or"
                + " missing. A value object with several components holds value objects too; only a wrapper - a"
                + " value of exactly one component - holds the primitive it wraps. A single yes/no fact may stay a"
                + " bool field: the type is told (Complete()) and answers (IsCompleted). A bool parameter is a flag"
                + " argument - SetCompleted(true) lets the caller set the state instead of triggering the behaviour -"
                + " except in the factory that rebuilds a stored object, which hands the stored fact back to the type"
                + " that holds it. Three or more states, or transitions with rules, are an enum or a value",
            arch =>
            {
                var markers = arch.Layout.Markers;
                var reconstituting = arch.Layout.ReconstitutingFactories.ToHashSet(StringComparer.OrdinalIgnoreCase);
                var blockNamespaces = new[]
                    {
                        markers.AggregateRoot, markers.Entity, markers.Value, markers.Id, markers.DomainEvent,
                        markers.IntegrationEvent, markers.DomainService, markers.Factory, markers.Specification,
                        markers.DomainException, markers.OutputPort, markers.Repository, markers.Store,
                    }
                    .Where(m => m.Contains('.'))
                    .Select(m => m[..m.LastIndexOf('.')])
                    .ToHashSet(StringComparer.Ordinal);
                var violations = new List<string>();
                foreach (var type in arch.Types
                    .Where(t => !t.IsCompilerGenerated && arch.InDomain(t))
                    .OrderBy(t => t.FullName, StringComparer.Ordinal))
                {
                    var runtime = arch.RuntimeType(type);
                    if (runtime is null || IsWrapperValue(runtime, markers) || IsFailure(runtime, markers)
                        || NestedInWrapperOrValue(runtime, markers))
                    {
                        continue;
                    }

                    var exempt = BuildingBlockMemberNames(runtime, blockNamespaces);
                    const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                        | BindingFlags.Static | BindingFlags.DeclaredOnly;
                    var bare = new List<string>();
                    var stateReported = false;
                    if (runtime.IsEnum && NegationPair(runtime) is { } pair)
                    {
                        bare.Add($"enum of {pair} names one fact and its negation - a Boolean in disguise");
                    }

                    foreach (var field in runtime.GetFields(declared & ~BindingFlags.Static))
                    {
                        if (field.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute))
                            || runtime.IsEnum)
                        {
                            continue;
                        }

                        if (IsBoolean(field.FieldType))
                        {
                            if (field.IsPublic && !field.IsInitOnly)
                            {
                                bare.Add($"field {field.Name} is a public Boolean anyone may set - a flag argument");
                            }

                            continue;
                        }

                        var found = BareTypesIn(field.FieldType);
                        if (found.Length > 0)
                        {
                            bare.Add($"field {field.Name} is {found}");
                            stateReported = true;
                        }
                    }

                    foreach (var property in runtime.GetProperties(declared & ~BindingFlags.Static))
                    {
                        if (exempt.Contains(property.Name) || property.GetIndexParameters().Length > 0
                            || property.Name == "EqualityContract")
                        {
                            continue;
                        }

                        if (IsBoolean(property.PropertyType))
                        {
                            if (HasPublicSetter(property))
                            {
                                bare.Add($"property {property.Name} is Boolean with a public setter - a flag argument");
                            }

                            continue;
                        }

                        var found = BareTypesIn(property.PropertyType);
                        if (found.Length > 0)
                        {
                            bare.Add($"property {property.Name} is {found}");
                            stateReported = true;
                        }
                    }

                    foreach (var method in runtime.GetMethods(declared))
                    {
                        if (method.IsSpecialName || PlatformMethods.Contains(method.Name) || exempt.Contains(method.Name)
                            || method.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)))
                        {
                            continue;
                        }

                        var predicate = IsBoolean(method.ReturnType);
                        var returned = BareTypesIn(method.ReturnType);
                        if (returned.Length > 0 && !predicate)
                        {
                            bare.Add($"{method.Name}() returns {returned}");
                        }

                        var rebuilds = method.IsStatic && method.ReturnType == runtime
                            && reconstituting.Contains(method.Name);
                        var parameters = method.GetParameters();
                        for (var i = 0; i < parameters.Length; i++)
                        {
                            if (rebuilds && IsBoolean(parameters[i].ParameterType))
                            {
                                continue;
                            }

                            var taken = BareTypesIn(parameters[i].ParameterType);
                            if (taken.Length > 0)
                            {
                                bare.Add($"{method.Name}(...) takes {taken} as parameter {i + 1}");
                            }
                        }
                    }

                    if (bare.Count > 0)
                    {
                        violations.Add($"{type.FullName}: {string.Join("; ", bare.OrderBy(b => b, StringComparer.Ordinal))}"
                            + (stateReported && InstanceFieldCount(runtime) == 1
                                ? $" - it has one field: mark it as a value or an id ({markers.Marker(nameof(DcaMarkers.Value))}) to count as a wrapper"
                                : ""));
                    }
                }

                DcaRule.Fail(
                    "Domain types must not hold bare primitives, strings or time types; a boolean only as a field or a predicate",
                    violations,
                    "wrap each in a value object that carries its rules - a value of one component may hold the primitive it wraps;"
                    + " replace a bool parameter or a public bool setter by a method that names the behaviour - Complete() instead of SetCompleted(true);"
                    + " hold a two-member enum of a fact and its negation as a bool field with a predicate");
            })
            .Experimental()
            .Selecting(
                "Classes, records, structs, enums and interfaces in <Module>.Domain of every module root, the shared"
                + " kernel's domain included, with their runtime type in the loaded assemblies - their declared"
                + " instance fields and properties and their declared methods, private ones included; constructors"
                + " are not selected, the members they fill are. Not selected: a wrapper value - a type assignable"
                + " to IValue or IId with exactly one instance field - with everything it declares; a type declared"
                + " inside a value or an id, such as the value's own error shapes, which carry the input it refused;"
                + " a failure - a type of the domain-exception or use-case-exception role; compiler-"
                + " generated members (a property's backing field, a record's EqualityContract, Deconstruct,"
                + " PrintMembers); property accessors and operators; Equals, GetHashCode, ToString and CompareTo; an"
                + " enum's members; a member that implements a building block's, such as a domain event's OccurredOn"
                + " and EventId. A field typed bool or bool? - a single yes/no fact - and a bool return - a question to"
                + " the object, a predicate - pass, and so does a bool property without a public setter (get-only, a"
                + " private or init setter); a bool parameter, a bool property with a public setter and a public non-readonly bool field are flag"
                + " arguments and do not. A bool parameter of the factory that rebuilds a stored object - a static"
                + " method returning its own type and named as configured, Reconstitute or Restore by default, case"
                + " ignored - passes.")
            .Checking(
                "No selected field, property, return type or parameter type involves string, bool, a numeric"
                + " primitive or char, a point in time (DateTime, DateTimeOffset, DateOnly, TimeOnly), or a bare Guid -"
                + " an identifier says whose it is through a typed id - nullable"
                + " and generic arguments and arrays included, so IReadOnlyList<string> counts. decimal, TimeSpan"
                + " and the project's own types pass. A field or a property typed bool or bool? and a method"
                + " returning one pass, unless anyone may set it - a public setter, a public non-readonly field; a bool among the parameters is a"
                + " flag argument and counts - except in the reconstituting factory, whose other parameters are checked"
                + " like any other - and so does an IReadOnlyList<bool>. A value object with several components is checked like"
                + " any other type: each component is a value object itself. A reported type with exactly one"
                + " instance field that is no value or id is told to carry the value or id role to count as a"
                + " wrapper. A domain enum with exactly two members that name one fact and its negation is a boolean in"
                + " disguise and is reported where it is declared: the pairs Yes/No, True/False, On/Off, Present/Absent,"
                + " Enabled/Disabled, and any X with NotX, NoX, NonX or UnX (compared case-insensitively, underscores"
                + " ignored). A two-member enum whose members have names of their own (for example Open/Closed) passes."
                + " An empty selection passes.");

    // ---------------------------------------------------------------------------------------------
    // Ownership
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// DCA-TAC-026 (experimental). An aggregate that belongs to someone is found through its owner: its repository
    /// offers a lookup by the aggregate's id and the owner's id, so a use case acting for a caller never has to load
    /// it by id alone.
    /// </summary>
    public static IDcaRule OwnedAggregatesAreLoadedThroughTheirOwner() =>
        DcaRule.Check(
            "DCA-TAC-026",
            "The repository of an owned aggregate declares a lookup by the aggregate's id and the owner's id",
            "An object loaded by its id alone is reachable by anyone who knows or guesses the id - the insecure direct"
            + " object reference of broken access control (OWASP Top 10, A01). An aggregate marked as owned belongs to"
            + " someone; its repository offers a lookup scoped to the owner, so a use case acting for a caller can load"
            + " it through the caller and an unscoped lookup is never the only way in. Whether the use case calls the"
            + " scoped lookup, and whether it proved the caller's right to a change of owner, is logic the rule does"
            + " not see",
            arch =>
            {
                var violations = new List<string>();
                var repositories = RepositoryInterfaces(arch).ToList();
                foreach (var aggregate in NonInterfaceTypes(arch).OfType<Class>()
                             .Where(c => c.IsAbstract != true
                                 && IsRole(arch, c, nameof(DcaMarkers.Owned))
                                 && IsRole(arch, c, nameof(DcaMarkers.AggregateRoot))))
                {
                    var runtime = arch.RuntimeType(aggregate);
                    if (runtime is null)
                    {
                        continue;
                    }

                    var ownerId = OwnerIdOf(arch, runtime);
                    if (ownerId is null || ownerId.IsGenericParameter)
                    {
                        violations.Add(
                            $"{aggregate.FullName} is owned but names no owner id type - implement the generic"
                            + $" {SimpleTypeName(arch.Layout.Markers.Owned)}<TOwnerId> with the owner's id type");
                        continue;
                    }

                    foreach (var repository in RepositoriesOf(arch, aggregate, runtime, repositories))
                    {
                        var repositoryType = arch.RuntimeType(repository);
                        if (repositoryType is null)
                        {
                            continue;
                        }

                        var aggregateId = AggregateIdOf(arch, runtime, repositoryType);
                        var methods = repositoryType.GetMethods()
                            .Concat(repositoryType.GetInterfaces().SelectMany(i => i.GetMethods()));
                        if (!methods.Any(m => IsScopedLookup(arch, m, runtime, aggregateId, ownerId)))
                        {
                            violations.Add(
                                $"{repository.FullName} declares no lookup taking {aggregateId?.Name ?? "the aggregate's id"}"
                                + $" and {ownerId.Name} for the owned aggregate {aggregate.FullName}");
                        }
                    }
                }

                DcaRule.Fail(
                    "The repository of an owned aggregate must declare a lookup by the aggregate's id and the owner's id,"
                    + " so the aggregate is never reachable by its id alone.",
                    violations,
                    "add a lookup such as FindByIdForOwnerAsync(id, ownerId) returning the aggregate, and load it through"
                    + " that method wherever a caller is known");
            })
            .Experimental()
            .Selecting(
                "Concrete classes below the root namespace assignable to both the owned role (by default IOwned of"
                + " the building blocks) and the aggregate-root role, with their runtime type in the loaded assemblies,"
                + " each with the repository interfaces that bind it: the first type argument of the generic"
                + " repository role, or - where the binding is raw or unresolved - the interface in the same context"
                + " named after the aggregate plus the repository suffix, with or without the leading I. An owned"
                + " aggregate without a repository is not selected.")
            .Checking(
                "The owner id type is the type argument of the generic interface the aggregate implements that carries"
                + " the owned role; an aggregate that implements only the non-generic role, or binds a generic parameter,"
                + " is reported. The aggregate's id type is the second type argument of the repository's binding, or"
                + " else the type of the aggregate's Id property. At least one method of the repository, inherited"
                + " interface methods included, takes a parameter of exactly the aggregate's id type and a further"
                + " parameter of exactly the owner id type - in either position, under any name, other parameters such"
                + " as a cancellation token allowed - and returns a type that involves the aggregate: the aggregate"
                + " itself, nullable, in a Task or ValueTask or another generic container. A method that answers only"
                + " yes or no does not count. Where the id type cannot be resolved, any parameter assignable to the id"
                + " role stands for it. Whether a use case calls the scoped lookup or the unscoped FindByIdAsync is not"
                + " checked; a generic intermediate port whose parameters are generic parameters is not seen through."
                + " An empty selection passes.");

    // ---------------------------------------------------------------------------------------------
    // Domain gateway
    // ---------------------------------------------------------------------------------------------

    /// <summary>The roles of the model types that receive a gateway only as a parameter.</summary>
    private static readonly string[] GatewayFreeRoles =
    {
        nameof(DcaMarkers.AggregateRoot), nameof(DcaMarkers.Entity), nameof(DcaMarkers.Value),
        nameof(DcaMarkers.Factory), nameof(DcaMarkers.Specification),
    };

    /// <summary>
    /// DCA-TAC-027 (experimental). An aggregate, entity, value, factory or specification receives a domain gateway only
    /// as a method parameter: it never holds one, never looks one up and never builds one. Read by reflection and from
    /// the IL of the type and its compiler-generated nested types, so a lambda and an async method count as their owner.
    /// </summary>
    public static IDcaRule ModelTypesReceiveADomainGatewayOnlyAsAParameter() =>
        DcaRule.Check(
            "DCA-TAC-027",
            "Aggregates, entities, values, factories and specifications receive a domain gateway only as a parameter",
            "A domain gateway only reads: it supplies a fact the model does not hold or a computation bound to a"
            + " technology. A model method that needs it takes it as a parameter, so the dependency stands in the"
            + " signature and the caller - a domain service or the use case - decides which implementation answers. A"
            + " gateway held in a field makes the model stateful towards the outside and survives into every later"
            + " call; a gateway looked up from a registry or built in place is a hidden dependency no signature shows."
            + " The service-locator form - a static registry the model asks for its services - is the one this rule"
            + " rejects",
            arch =>
            {
                var markers = arch.Layout.Markers;
                bool IsGateway(Type? t) => t is not null
                    && InvolvedRuntimeTypes(t).Any(i => markers.Is(nameof(DcaMarkers.DomainGateway), i));
                const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static | BindingFlags.DeclaredOnly;
                var violations = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var type in NonInterfaceTypes(arch)
                             .Where(t => !IsRole(arch, t, nameof(DcaMarkers.DomainGateway))
                                 && GatewayFreeRoles.Any(role => IsRole(arch, t, role))))
                {
                    var runtime = arch.RuntimeType(type);
                    if (runtime is null)
                    {
                        continue;
                    }

                    foreach (var field in runtime.GetFields(declared).Where(f => !f.Name.Contains("k__BackingField", StringComparison.Ordinal)))
                    {
                        if (IsGateway(field.FieldType))
                        {
                            violations.Add($"{runtime.FullName} has field '{field.Name}' holding a domain gateway");
                        }
                    }

                    foreach (var property in runtime.GetProperties(declared))
                    {
                        if (IsGateway(property.PropertyType))
                        {
                            violations.Add($"{runtime.FullName} has property '{property.Name}' holding a domain gateway");
                        }
                    }

                    foreach (var method in runtime.GetMethods(declared).Where(m => !m.IsSpecialName))
                    {
                        if (IsGateway(method.ReturnType))
                        {
                            violations.Add($"{runtime.FullName}.{method.Name}() returns a domain gateway - a locator for its callers");
                        }
                    }

                    bool Own(Type? t) => t is not null
                        && (t == runtime || (t.FullName ?? "").StartsWith(runtime.FullName + "+", StringComparison.Ordinal));
                    foreach (var unit in new IntraClassCalls(runtime).Units
                                 .Where(u => u.DeclaringType == runtime || u.DeclaringType?.Name.StartsWith('<') == true))
                    {
                        var site = $"{runtime.FullName}.{IntraClassCalls.DisplayName(unit)}";
                        foreach (var (_, operand) in IntraClassCalls.IlInstructions(unit))
                        {
                            switch (operand)
                            {
                                case ConstructorInfo constructor
                                    when markers.Is(nameof(DcaMarkers.DomainGateway), constructor.DeclaringType):
                                    violations.Add($"{site} constructs the domain gateway {constructor.DeclaringType!.FullName}");
                                    break;
                                case MethodInfo called
                                    when !Own(called.DeclaringType)
                                        && !markers.Is(nameof(DcaMarkers.DomainGateway), called.DeclaringType)
                                        && markers.Is(nameof(DcaMarkers.DomainGateway), called.ReturnType):
                                    violations.Add($"{site} obtains a domain gateway from {called.DeclaringType!.FullName}.{called.Name}()");
                                    break;
                                case FieldInfo read
                                    when !Own(read.DeclaringType)
                                        && markers.Is(nameof(DcaMarkers.DomainGateway), read.FieldType):
                                    violations.Add($"{site} obtains a domain gateway from the field {read.DeclaringType!.FullName}.{read.Name}");
                                    break;
                            }
                        }
                    }
                }

                DcaRule.Fail(
                    "Aggregates, entities, values, factories and specifications must receive a domain gateway only as a"
                    + " method parameter - never hold it, look it up or build it.",
                    violations.ToList(),
                    "take the gateway as a parameter of the method that needs it, and let the domain service or the use"
                    + " case pass it in");
            })
            .Experimental()
            .Selecting(
                "Non-interface types below the root namespace - classes, records and structs, abstract ones included -"
                + " assignable to the aggregate-root, entity, value, factory or specification role, with their runtime"
                + " type in the loaded assemblies; a type that is itself assignable to the domain-gateway role is not"
                + " selected.")
            .Checking(
                "A type assignable to the domain-gateway role (by default IDomainGateway of the building blocks) appears"
                + " in none of these places: a field or property the type declares, static ones included, through its"
                + " type, arrays or generic arguments; the return type of a method the type declares, generic arguments"
                + " included; a method or property getter the type calls on another type whose return type is a"
                + " gateway - a registry or locator lookup; a field of another type the type reads whose type is a"
                + " gateway; a constructor of a gateway implementation the type calls. The compiler-generated types"
                + " nested in it - a lambda's closure, an async method's state machine - count as the type. A gateway"
                + " taken as a constructor or method parameter and the calls made on it pass - a constructor that"
                + " keeps it in a field or property is reported for the member. Inherited members are reported on the"
                + " type that declares them. A domain service and the application may use the gateway freely. An"
                + " empty selection passes.");

    // ---------------------------------------------------------------------------------------------
    // The cut of the domain model along aggregate boundaries
    // ---------------------------------------------------------------------------------------------

    private static bool IsCutAggregateRoot(DcaArchitecture arch, IType type) =>
        type is not Interface && !type.IsCompilerGenerated && !type.IsGenericParameter
        && type is not Class { IsAbstract: true }
        && IsRole(arch, type, nameof(DcaMarkers.AggregateRoot));

    private static ModelPackages CutOf(DcaArchitecture arch) => new(arch, t => IsCutAggregateRoot(arch, t));

    /// <summary>DCA-TAC-028 (experimental). Every aggregate root lives in a namespace of its own below the model namespace.</summary>
    public static IDcaRule AggregateRootsLiveInAPackageOfTheirOwn() =>
        DcaRule.Check(
            "DCA-TAC-028",
            "Every aggregate root lives in a package of its own below the model package",
            "The model package is cut along the consistency boundaries: one sub-package per aggregate holds its root,"
            + " its entities, the values only it uses, its factories, its domain events, the specifications over it and"
            + " its domain exceptions. A reader finds an aggregate by its"
            + " package, and what belongs to two aggregates shows itself by sitting above them. Two roots in one"
            + " package, or a root loose in the model package, blur the boundary the transaction keeps",
            arch =>
            {
                var cut = CutOf(arch);
                var violations = new List<string>();
                var rootsByPackage = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var root in arch.Types.Where(t => IsCutAggregateRoot(arch, t)))
                {
                    if (cut.InModelPackageItself(root))
                    {
                        violations.Add($"{root.FullName} sits directly in the model package {root.Namespace?.FullName}");
                    }
                    else if (cut.SubPackage(root) is { } sub)
                    {
                        if (!rootsByPackage.TryGetValue(sub, out var roots))
                        {
                            rootsByPackage[sub] = roots = new List<string>();
                        }

                        roots.Add(root.FullName);
                    }
                }

                foreach (var (package, roots) in rootsByPackage.Where(e => e.Value.Count > 1))
                {
                    violations.Add($"the aggregate package {package} holds several aggregate roots: "
                        + string.Join(", ", roots.OrderBy(r => r, StringComparer.Ordinal)));
                }

                DcaRule.Fail(
                    "Every aggregate root must live in a package of its own below the model package.",
                    violations.OrderBy(v => v, StringComparer.Ordinal).ToList(),
                    "move each aggregate root with its entities, the values only it uses, its factories, its domain events,"
                    + " the specifications over it and its domain exceptions into a package of its own below the model package, named after the aggregate");
            })
            .Experimental()
            .Selecting(
                "Concrete types assignable to the aggregate-root role that the layout places in a domain model - the"
                + " configured model segment of a domain layer, at any depth. A root outside the domain model is not"
                + " selected.")
            .Checking(
                "No selected root sits directly in its model package, and no two roots share the sub-package directly"
                + " below the model package - their aggregate package. A root deeper inside its aggregate package"
                + " belongs to that package. Roots of different contexts never share a model package. An empty"
                + " selection passes.");

    /// <summary>DCA-TAC-029 (experimental). An entity lives in the namespace of the aggregate root that holds it.</summary>
    public static IDcaRule EntitiesLiveInThePackageOfTheirAggregate() =>
        DcaRule.Check(
            "DCA-TAC-029",
            "An entity lives in the package of its aggregate root",
            "An entity has no life outside its aggregate: the root guards its invariants and the repository loads and"
            + " saves it with the root. Its place in the code says the same - the aggregate package of the root that"
            + " holds it. An entity elsewhere reads as shared, and an entity two aggregates hold is one aggregate too"
            + " many",
            arch =>
            {
                var cut = CutOf(arch);
                var holders = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                foreach (var root in arch.Types.Where(t => IsCutAggregateRoot(arch, t)))
                {
                    if (cut.SubPackage(root) is not { } rootPackage)
                    {
                        continue;
                    }

                    var open = new Stack<IType>(new[] { root });
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    while (open.Count > 0)
                    {
                        var holder = open.Pop();
                        if (!seen.Add(holder.FullName))
                        {
                            continue;
                        }

                        foreach (var member in InstanceDataMembers(arch, holder))
                        {
                            foreach (var involved in member.ElementTypes.Prepend(member.Type))
                            {
                                if (involved is not Interface && IsConcreteNonRootEntity(arch, involved))
                                {
                                    if (!holders.TryGetValue(involved.FullName, out var owners))
                                    {
                                        holders[involved.FullName] = owners = new SortedSet<string>(StringComparer.Ordinal);
                                    }

                                    owners.Add(rootPackage);
                                    open.Push(involved);
                                }
                            }
                        }
                    }
                }

                var violations = new List<string>();
                foreach (var entity in NonRootEntities(arch).Where(e => cut.ModelPackage(e) is not null))
                {
                    var owners = holders.TryGetValue(entity.FullName, out var found) ? found : new SortedSet<string>();
                    var own = cut.SubPackage(entity);
                    if (owners.Count > 1)
                    {
                        violations.Add($"{entity.FullName} is held by the aggregates of several packages: {string.Join(", ", owners)}");
                    }
                    else if (owners.Count == 1)
                    {
                        if (own != owners.Min)
                        {
                            violations.Add($"{entity.FullName} is held by the aggregate root in {owners.Min} but sits in {entity.Namespace?.FullName}");
                        }
                    }
                    else if (cut.AggregatePackage(entity) is null)
                    {
                        violations.Add($"{entity.FullName} is held by no aggregate root and sits in {entity.Namespace?.FullName}, which holds no aggregate root");
                    }
                }

                DcaRule.Fail(
                    "Every entity must live in the aggregate package of the root that holds it.",
                    violations.OrderBy(v => v, StringComparer.Ordinal).ToList(),
                    "move the entity into the package of the aggregate root that holds it; an entity two aggregates need"
                    + " is a sign of a missing aggregate or of a value");
            })
            .Experimental()
            .Selecting(
                "Non-interface types assignable to the entity role but not to the aggregate-root role that the layout"
                + " places in a domain model.")
            .Checking(
                "The owning root of an entity is the aggregate root whose instance state holds it - through a field's"
                + " or property's type, arrays or generic arguments, directly or through other entities it holds. An"
                + " entity held by roots of one aggregate package sits in that package or below it; an entity held by"
                + " roots of two or more aggregate packages is reported; an entity no root holds sits in an aggregate"
                + " package - a sub-package of the model package that holds an aggregate root. Roots that sit directly"
                + " in the model package hold nothing for this rule. An empty selection passes.");

    /// <summary>DCA-TAC-030 (experimental). A type in one aggregate namespace is not used by another aggregate namespace.</summary>
    public static IDcaRule AggregatePackagesDoNotUseEachOther() =>
        DcaRule.Check(
            "DCA-TAC-030",
            "A type in one aggregate package is not used by another aggregate package",
            "What one aggregate owns, another does not touch: the other aggregate is referenced by an identity, and an"
            + " identity or a value two aggregates need belongs to both - it lives in the model package above them,"
            + " the lowest common package. Domain services, read models, the application and the adapters span"
            + " aggregates and may use any of them",
            arch =>
            {
                var cut = CutOf(arch);
                var violations = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var type in arch.Types.Where(t => !t.IsGenericParameter))
                {
                    if (cut.AggregatePackage(type) is not { } from)
                    {
                        continue;
                    }

                    foreach (var target in type.Dependencies.Select(d => d.Target).Distinct())
                    {
                        if (cut.AggregatePackage(target) is { } to && to != from)
                        {
                            violations.Add($"{type.FullName} in {from} uses {target.FullName} of the aggregate package {to}");
                        }
                    }
                }

                DcaRule.Fail(
                    "An aggregate package must not use a type of another aggregate package; move a type two aggregates"
                    + " need into the model package.",
                    violations.ToList(),
                    "move the type both aggregates need - an identity, a value - into the model package, and reference"
                    + " the other aggregate by its identity only");
            })
            .Experimental()
            .Selecting(
                "Types in an aggregate package: a sub-package directly below the model package of a domain layer, at"
                + " any depth, that holds a concrete type assignable to the aggregate-root role.")
            .Checking(
                "No selected type depends - by field, member signature, call, constructor, inheritance, attribute or"
                + " any other dependency the assembly records - on a type of another aggregate package of the same"
                + " model package. Dependencies on the model package itself, on concept modules (sub-packages without"
                + " an aggregate root) and on everything outside the model package pass. An empty selection passes.");

    /// <summary>DCA-TAC-031 (experimental). The model namespace itself depends on no sub-namespace of it.</summary>
    public static IDcaRule ModelPackageDependsOnNoSubPackage() =>
        DcaRule.Check(
            "DCA-TAC-031",
            "The model package itself depends on no aggregate or concept sub-package",
            "The model package holds what several aggregates share; the sub-packages build on it. A shared type that"
            + " reaches down into one aggregate or concept module is not shared - it belongs to that package - and the"
            + " dependency runs in a circle through the model",
            arch =>
            {
                var cut = CutOf(arch);
                var violations = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var type in arch.Types.Where(t => !t.IsGenericParameter && cut.InModelPackageItself(t)))
                {
                    var model = cut.ModelPackage(type)!;
                    foreach (var target in type.Dependencies.Select(d => d.Target).Distinct())
                    {
                        if (cut.SubPackage(target) is { } sub && sub.StartsWith(model + ".", StringComparison.Ordinal))
                        {
                            violations.Add($"{type.FullName} uses {target.FullName} of the sub-package {sub}");
                        }
                    }
                }

                DcaRule.Fail(
                    "The model package must not depend on its sub-packages; move the type into the sub-package it serves"
                    + " or the shared type up into the model package.",
                    violations.ToList(),
                    "move the type into the sub-package it serves, or move the type it uses up into the model package");
            })
            .Experimental()
            .Selecting(
                "Types that sit directly in the model package of a domain layer - not in a sub-package of it.")
            .Checking(
                "No selected type depends - by any dependency the assembly records - on a type in a sub-package of its"
                + " own model package, whether that sub-package holds an aggregate root or not. An empty selection"
                + " passes.");

    /// <summary>The aggregate namespace of a runtime type, when it is a concrete aggregate root of the domain model.</summary>
    private static string? AggregatePackageOfRoot(DcaArchitecture arch, ModelPackages cut, Type type)
    {
        var modelled = arch.TypeNamed(type.FullName) ?? arch.TypeNamed(type.FullName?.Replace('+', '.'));
        return modelled is not null && IsCutAggregateRoot(arch, modelled) ? cut.AggregatePackage(modelled) : null;
    }

    /// <summary>
    /// The shared check of DCA-TAC-032..034: each subject with exactly one aggregate namespace of its own model
    /// namespace sits in it; with several, reported only where <paramref name="severalReported"/> says so.
    /// </summary>
    private static List<string> PlacedWithTheirAggregate(
        ModelPackages cut,
        IEnumerable<(IType Subject, IEnumerable<string> Packages)> subjects,
        string verb,
        bool severalReported)
    {
        var violations = new List<string>();
        foreach (var (subject, packages) in subjects)
        {
            var model = cut.ModelPackageOfLayer(subject);
            var owners = new SortedSet<string>(
                packages.Where(p => model is not null && p.StartsWith(model + ".", StringComparison.Ordinal)),
                StringComparer.Ordinal);
            if (owners.Count == 1)
            {
                if (cut.SubPackage(subject) != owners.Min)
                {
                    violations.Add($"{subject.FullName} is {verb} the aggregate in {owners.Min} but sits in {subject.Namespace?.FullName}");
                }
            }
            else if (owners.Count > 1 && severalReported)
            {
                violations.Add($"{subject.FullName} is raised by the aggregates of several packages: {string.Join(", ", owners)}");
            }
        }

        return violations.OrderBy(v => v, StringComparer.Ordinal).ToList();
    }

    /// <summary>DCA-TAC-032 (experimental). A domain event lives in the namespace of the aggregate that raises it.</summary>
    public static IDcaRule DomainEventsLiveWithTheAggregateThatRaisesThem() =>
        DcaRule.Check(
            "DCA-TAC-032",
            "A domain event lives in the package of the aggregate that raises it",
            "The aggregate whose state change the event records owns it; the event sits beside the root that raises"
            + " it, so the aggregate package shows what the aggregate does and what it announces. An event raised by"
            + " two aggregates is two facts under one name",
            arch =>
            {
                var cut = CutOf(arch);
                var events = NonInterfaceTypes(arch)
                    .Where(t => !(t is Class { IsAbstract: true })
                        && IsRole(arch, t, nameof(DcaMarkers.DomainEvent))
                        && cut.ModelPackageOfLayer(t) is not null)
                    .ToList();
                var byName = events.ToDictionary(e => e.FullName, StringComparer.Ordinal);
                var raisers = events.ToDictionary(e => e.FullName, _ => new SortedSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
                foreach (var type in NonInterfaceTypes(arch))
                {
                    if (cut.AggregatePackage(type) is not { } from || arch.RuntimeType(type) is not { } runtime)
                    {
                        continue;
                    }

                    foreach (var unit in new IntraClassCalls(runtime).Units)
                    {
                        foreach (var (_, operand) in IntraClassCalls.IlInstructions(unit))
                        {
                            var built = operand switch
                            {
                                ConstructorInfo c => c.DeclaringType,
                                MethodInfo { IsStatic: true } m when m.DeclaringType is { } d && m.ReturnType == d => d,
                                _ => null,
                            };
                            if (built is null)
                            {
                                continue;
                            }

                            var name = built.IsGenericType ? built.GetGenericTypeDefinition().FullName : built.FullName;
                            if (name is null || !byName.ContainsKey(name))
                            {
                                continue;
                            }

                            var site = unit.DeclaringType?.FullName ?? "";
                            if (site == name || site.StartsWith(name + "+", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            raisers[name].Add(from);
                        }
                    }
                }

                DcaRule.Fail(
                    "Every domain event must live in the package of the aggregate that raises it.",
                    PlacedWithTheirAggregate(cut, events.Select(e => (e, (IEnumerable<string>)raisers[e.FullName])), "raised by", true),
                    "move the event into the package of the aggregate that raises it; an event two aggregates raise is two"
                    + " events");
            })
            .Experimental()
            .Selecting(
                "Concrete types assignable to the domain-event role that the layout places in a domain layer, with"
                + " their runtime type in the loaded assemblies.")
            .Checking(
                "An event is raised by an aggregate package when a type there - its nested types, closures and state"
                + " machines included - constructs it: a newobj of one of its constructors in the IL, or a call of a static method of the event that"
                + " returns it. Constructions"
                + " inside the event type itself do not count, and only aggregate packages of the event's own model"
                + " package count. Raised by one aggregate package, the event sits in that package or below it; raised"
                + " by two or more, it is reported; raised by none - only a domain service builds it, say - it is not"
                + " checked and left to review. An empty selection passes.");

    /// <summary>DCA-TAC-033 (experimental). A specification over one aggregate lives in that aggregate's namespace.</summary>
    public static IDcaRule SpecificationsLiveWithTheAggregateTheyTest() =>
        DcaRule.Check(
            "DCA-TAC-033",
            "A specification over one aggregate lives in that aggregate's package",
            "A specification is a rule about one aggregate's state; it belongs to that aggregate as much as its"
            + " invariants do. A specification over two aggregates takes both and is a domain service",
            arch =>
            {
                var cut = CutOf(arch);
                const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static | BindingFlags.DeclaredOnly;
                var subjects = new List<(IType, IEnumerable<string>)>();
                foreach (var spec in NonInterfaceTypes(arch).Where(t =>
                             t.Name != arch.Layout.SpecificationSuffix
                             && t.FullName != arch.Layout.Markers.Specification
                             && (AdvancedPatternRules.IsSpecificationRole(arch, t)
                                 || t.Name.EndsWith(arch.Layout.SpecificationSuffix, StringComparison.Ordinal))
                             && cut.ModelPackageOfLayer(t) is not null))
                {
                    if (arch.RuntimeType(spec) is not { } runtime)
                    {
                        continue;
                    }

                    var over = runtime.GetMethods(declared).SelectMany(m => m.GetParameters()).Select(p => p.ParameterType)
                        .Concat(new[] { runtime.BaseType }.OfType<Type>().Concat(runtime.GetInterfaces())
                            .Where(s => s.IsGenericType).SelectMany(s => s.GetGenericArguments()))
                        .SelectMany(InvolvedRuntimeTypes)
                        .Select(t => AggregatePackageOfRoot(arch, cut, t))
                        .OfType<string>()
                        .ToList();
                    subjects.Add((spec, over));
                }

                DcaRule.Fail(
                    "Every specification over one aggregate must live in that aggregate's package.",
                    PlacedWithTheirAggregate(cut, subjects, "over", false),
                    "move the specification into the package of the aggregate it tests");
            })
            .Experimental()
            .Selecting(
                "Non-interface types that the layout places in a domain layer and that are assignable to the configured"
                + " specification role or whose simple name ends with Specification, the role's own type and a type"
                + " named exactly Specification excluded, with their runtime type in the loaded assemblies.")
            .Checking(
                "A specification is over the aggregate roots that appear - themselves, in arrays or as generic"
                + " arguments at any depth - as the type of a parameter of a method it declares, or as a type argument"
                + " of a generic base type or interface it extends or implements; only roots of its own model package,"
                + " mapped to their aggregate package. Over one aggregate package, the specification sits in that"
                + " package or below it; over two or more - a domain service - or over none, it is not checked. Generic"
                + " combinators take no root and are never over anything. An empty selection passes.");

    /// <summary>DCA-TAC-034 (experimental). A factory of an aggregate lives in that aggregate's namespace.</summary>
    public static IDcaRule FactoriesLiveWithTheAggregateTheyBuild() =>
        DcaRule.Check(
            "DCA-TAC-034",
            "A factory of an aggregate lives in that aggregate's package",
            "A factory builds one aggregate whole and valid; it knows the aggregate's inside and changes with it. A"
            + " factory that builds from several aggregates is a domain service",
            arch =>
            {
                var cut = CutOf(arch);
                const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static | BindingFlags.DeclaredOnly;
                var subjects = new List<(IType, IEnumerable<string>)>();
                foreach (var factory in NonInterfaceTypes(arch).Where(t =>
                             IsRole(arch, t, nameof(DcaMarkers.Factory)) && cut.ModelPackageOfLayer(t) is not null))
                {
                    if (arch.RuntimeType(factory) is not { } runtime)
                    {
                        continue;
                    }

                    var of = runtime.GetMethods(declared).Select(m => m.ReturnType)
                        .SelectMany(InvolvedRuntimeTypes)
                        .Select(t => AggregatePackageOfRoot(arch, cut, t))
                        .OfType<string>()
                        .ToList();
                    subjects.Add((factory, of));
                }

                DcaRule.Fail(
                    "Every factory of one aggregate must live in that aggregate's package.",
                    PlacedWithTheirAggregate(cut, subjects, "a factory of", false),
                    "move the factory into the package of the aggregate it builds");
            })
            .Experimental()
            .Selecting(
                "Non-interface types assignable to the factory role that the layout places in a domain layer, with"
                + " their runtime type in the loaded assemblies.")
            .Checking(
                "A factory is of the aggregate roots that appear in the return type of a method it declares - the type"
                + " itself or any of its generic arguments, at any depth, so Task<T> and T? count; only roots of its own"
                + " model package, mapped to their aggregate package. Of one aggregate package, the factory sits in that"
                + " package or below it; of two or more - a domain service - or of none, it is not checked. An empty"
                + " selection passes.");

    /// <summary>The owner id type an aggregate binds on the generic interface that carries the owned role.</summary>
    private static Type? OwnerIdOf(DcaArchitecture arch, Type aggregate)
    {
        foreach (var candidate in aggregate.GetInterfaces())
        {
            if (candidate.IsGenericType
                && candidate.GetGenericArguments().Length == 1
                && DcaMarkers.CarriesRole(candidate.GetGenericTypeDefinition(), arch.Layout.Markers.Owned))
            {
                return candidate.GetGenericArguments()[0];
            }
        }

        return null;
    }

    /// <summary>The repository interfaces that bind the aggregate, by type argument or, raw, by name.</summary>
    private static IEnumerable<Interface> RepositoriesOf(
        DcaArchitecture arch, IType aggregate, Type runtime, IReadOnlyList<Interface> repositories)
    {
        var context = arch.RootContextNamespace(NamespaceOf(aggregate));
        foreach (var repository in repositories)
        {
            var bound = BoundAggregateArgument(arch, repository);
            if (bound is not null)
            {
                if (!bound.IsGenericParameter && bound == runtime)
                {
                    yield return repository;
                }

                continue;
            }

            var expected = aggregate.Name + arch.Layout.RepositorySuffix;
            if ((repository.Name == expected || repository.Name == "I" + expected)
                && arch.RootContextNamespace(NamespaceOf(repository)) == context)
            {
                yield return repository;
            }
        }
    }

    /// <summary>The aggregate's id type: the repository binding's second argument, else the aggregate's Id property.</summary>
    private static Type? AggregateIdOf(DcaArchitecture arch, Type aggregate, Type repository)
    {
        foreach (var candidate in repository.GetInterfaces())
        {
            if (candidate.IsGenericType
                && DcaMarkers.CarriesRole(candidate.GetGenericTypeDefinition(), arch.Layout.Markers.Repository)
                && candidate.GetGenericArguments().Length > 1
                && !candidate.GetGenericArguments()[1].IsGenericParameter)
            {
                return candidate.GetGenericArguments()[1];
            }
        }

        return aggregate.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance)?.PropertyType is { } id
            && DcaMarkers.IsAssignableToByName(id, arch.Layout.Markers.Id)
            ? id
            : null;
    }

    private static bool IsScopedLookup(DcaArchitecture arch, MethodInfo method, Type aggregate, Type? aggregateId, Type ownerId)
    {
        if (!InvolvesType(method.ReturnType, aggregate))
        {
            return false;
        }

        var parameters = method.GetParameters().Select(p => p.ParameterType).ToList();
        if (!parameters.Remove(ownerId))
        {
            return false;
        }

        return parameters.Any(p => aggregateId is not null
            ? p == aggregateId
            : DcaMarkers.IsAssignableToByName(p, arch.Layout.Markers.Id));
    }

    /// <summary>Whether the type is the target or carries it in a generic argument or an array, nullable included.</summary>
    private static bool InvolvesType(Type type, Type target)
    {
        if (type == target)
        {
            return true;
        }

        if (type.IsArray && type.GetElementType() is { } element)
        {
            return InvolvesType(element, target);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(a => InvolvesType(a, target));
    }

    private static string SimpleTypeName(string fullName) =>
        fullName.Contains('.') ? fullName[(fullName.LastIndexOf('.') + 1)..] : fullName;

    /// <summary>A bool or a nullable bool: a yes/no fact as a field or a property, a predicate as a return type.</summary>
    private static bool IsBoolean(Type type) => type == typeof(bool) || type == typeof(bool?);

    /// <summary>
    /// A setter anyone may call - public and not init-only. It takes the bool as a parameter, so it is a flag argument.
    /// </summary>
    private static bool HasPublicSetter(PropertyInfo property)
    {
        var setter = property.SetMethod;
        return setter is { IsPublic: true }
            && !setter.ReturnParameter.GetRequiredCustomModifiers()
                .Contains(typeof(System.Runtime.CompilerServices.IsExternalInit));
    }

    /// <summary>A value or an identifier of exactly one instance field: it wraps that field's primitive.</summary>
    private static bool IsWrapperValue(Type runtime, DcaMarkers markers) =>
        (markers.Is(nameof(DcaMarkers.Value), runtime) || markers.Is(nameof(DcaMarkers.Id), runtime))
        && InstanceFieldCount(runtime) == 1;

    private static int InstanceFieldCount(Type runtime) =>
        runtime.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Length;

    /// <summary>A failure reports what was refused - the raw input included - and is no value itself.</summary>
    private static bool IsFailure(Type runtime, DcaMarkers markers) =>
        markers.Is(nameof(DcaMarkers.DomainException), runtime) || markers.Is(nameof(DcaMarkers.PortException), runtime);

    /// <summary>
    /// A type declared inside a value or an id - the value's own error shapes, which carry the input it refused.
    /// "With everything it declares" holds for its nested types too.
    /// </summary>
    private static bool NestedInWrapperOrValue(Type runtime, DcaMarkers markers)
    {
        for (var enclosing = runtime.DeclaringType; enclosing is not null; enclosing = enclosing.DeclaringType)
        {
            if (markers.Is(nameof(DcaMarkers.Value), enclosing) || markers.Is(nameof(DcaMarkers.Id), enclosing))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The names of the members a building block the type implements or derives from declares.</summary>
    private static HashSet<string> BuildingBlockMemberNames(Type runtime, HashSet<string> blockNamespaces)
    {
        var supertypes = runtime.GetInterfaces().AsEnumerable();
        for (var b = runtime.BaseType; b is not null; b = b.BaseType)
        {
            supertypes = supertypes.Append(b);
        }

        return supertypes
            .Where(s => s.Namespace is not null && blockNamespaces.Contains(s.Namespace))
            .SelectMany(s => s.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            .Select(m => m.Name)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The bare types a declared type involves - nullable, array and generic arguments included; "" when none.</summary>
    private static string BareTypesIn(Type type)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Stack<Type>();
        pending.Push(type);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (current.IsByRef || current.IsArray || current.IsPointer)
            {
                pending.Push(current.GetElementType()!);
                continue;
            }

            if (BareTypes.Contains(current))
            {
                found.Add(current.Name);
            }

            if (current.IsGenericType)
            {
                foreach (var argument in current.GetGenericArguments())
                {
                    pending.Push(argument);
                }
            }
        }

        return string.Join(", ", found);
    }

    /// <summary>The neutral factory name, as C# spells it.</summary>
    private const string NeutralFactoryName = "Of";

    private static string Signature(MethodInfo method) =>
        string.Join(", ", method.GetParameters().Select(p => p.ParameterType.FullName ?? p.ParameterType.Name));

    // ---------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------

    /// <summary>Loaded classes, structs and enums (no interfaces, no compiler-generated types).</summary>
    private static IEnumerable<IType> NonInterfaceTypes(DcaArchitecture arch) =>
        arch.Types.Where(t => t is not Interface && !t.IsCompilerGenerated && !t.IsGenericParameter);

    private static IEnumerable<IType> ConcreteTypesAssignableTo(DcaArchitecture arch, string role) =>
        NonInterfaceTypes(arch).Where(t => IsRole(arch, t, role));

    /// <summary>Concrete, non-record aggregate root classes (no interfaces, structs, abstract bases or records).</summary>
    private static IEnumerable<Class> AggregateRootClasses(DcaArchitecture arch) =>
        NonInterfaceTypes(arch).OfType<Class>()
            .Where(c => c.IsAbstract != true && !IsRecord(c) && IsRole(arch, c, nameof(DcaMarkers.AggregateRoot)));

    /// <summary>
    /// The public instance constructors a class declares itself, read by reflection where the runtime type is
    /// available (static constructors excluded) and from the ArchUnitNET members otherwise.
    /// </summary>
    private static IEnumerable<string> PublicInstanceConstructors(DcaArchitecture arch, Class type)
    {
        var runtime = arch.RuntimeType(type);
        if (runtime is not null)
        {
            return runtime
                .GetConstructors(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(c => $"{runtime.Name}({string.Join(", ", c.GetParameters().Select(p => p.ParameterType.Name))})")
                .ToList();
        }

        return type.GetMethodMembers()
            .Where(m => m.MethodForm == MethodForm.Constructor && m.IsStatic != true && m.Visibility == Visibility.Public)
            .Select(m => m.FullName)
            .ToList();
    }

    private static IEnumerable<IType> NonRootEntities(DcaArchitecture arch) =>
        ConcreteTypesAssignableTo(arch, nameof(DcaMarkers.Entity)).Where(t => !IsRole(arch, t, nameof(DcaMarkers.AggregateRoot)));

    /// <summary>
    /// The aggregate type a repository interface binds: the first type argument of the generic
    /// repository role it implements. Null when the role is not generic, is used raw, or when the
    /// runtime type cannot be resolved — the rule then falls back to resolving the aggregate by name.
    /// </summary>
    private static Type? BoundAggregateArgument(DcaArchitecture arch, IType repository)
    {
        var runtime = arch.RuntimeType(repository);
        if (runtime is null)
        {
            return null;
        }

        foreach (var candidate in runtime.GetInterfaces())
        {
            if (candidate.IsGenericType
                && DcaMarkers.CarriesRole(candidate.GetGenericTypeDefinition(), arch.Layout.Markers.Repository))
            {
                var arguments = candidate.GetGenericArguments();
                if (arguments.Length > 0)
                {
                    return arguments[0];
                }
            }
        }

        return null;
    }

    private static IEnumerable<Interface> RepositoryInterfaces(DcaArchitecture arch) =>
        arch.Interfaces.Where(i => i.Name != arch.Layout.RepositorySuffix && IsRole(arch, i, nameof(DcaMarkers.Repository)));

    /// <summary>
    /// DCA-TAC-035 (experimental). An aggregate root is taken or returned whole by exactly one output port - its
    /// repository. Ids and values of the root may appear in any port.
    /// </summary>
    public static IDcaRule AggregateRootsAreCarriedByTheirRepositoryOnly() =>
        DcaRule.Check(
            "DCA-TAC-035",
            "An aggregate root is taken or returned whole by its repository only",
            "The repository is the one way an aggregate enters and leaves the store, so its invariants hold across one"
            + " transaction boundary. A second port that takes or returns the root whole - another repository, a store,"
            + " a gateway - is a second writer or reader of the same consistency boundary: the two drift apart and the"
            + " aggregate is persisted twice. Other ports carry the root's id or the values they need",
            arch =>
            {
                var markers = arch.Layout.Markers;
                var portsOf = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                var repositories = new HashSet<string>(StringComparer.Ordinal);
                foreach (var port in arch.RuntimeTypes()
                    .Where(t => t.IsInterface && markers.Is(nameof(DcaMarkers.OutputPort), t)))
                {
                    var portName = $"{port.Namespace}.{port.Name.Split('`')[0]}";
                    if (markers.Is(nameof(DcaMarkers.Repository), port))
                    {
                        repositories.Add(portName);
                    }

                    foreach (var root in HexagonalRules.InvolvedBySignature(port).Values.SelectMany(t => t)
                        .Where(t => !t.IsInterface && !t.IsAbstract && !t.IsGenericParameter
                            && markers.Is(nameof(DcaMarkers.AggregateRoot), t)))
                    {
                        var rootName = $"{root.Namespace}.{root.Name}";
                        if (!portsOf.TryGetValue(rootName, out var ports))
                        {
                            portsOf[rootName] = ports = new SortedSet<string>(StringComparer.Ordinal);
                        }

                        ports.Add(portName);
                    }
                }

                var violations = new List<string>();
                foreach (var (root, ports) in portsOf)
                {
                    if (ports.Count > 1)
                    {
                        violations.Add($"{root} is taken or returned by {ports.Count} output ports: {string.Join(", ", ports)}");
                    }
                    else if (!repositories.Contains(ports.First()))
                    {
                        violations.Add($"{root} is taken or returned by {ports.First()}, which is no repository");
                    }
                }

                DcaRule.Fail(
                    "An aggregate root must be taken or returned whole by its repository only.",
                    violations,
                    "keep the root in its repository; give the other port the root's id or the values it needs");
            })
            .Experimental()
            .Selecting(
                "Every interface in the loaded assemblies assignable to the output-port role - repositories, stores,"
                + " gateways and every other output port alike - with its methods, the methods of the interfaces it"
                + " extends included with their type arguments; property getters count as methods.")
            .Checking(
                "For each concrete type assignable to the aggregate-root role, the output ports whose method parameter"
                + " types or return types name it - the type itself, an array of it or a generic argument at any depth,"
                + " so Task<T>, T? and IReadOnlyList<T> count - are at most one, and that one is assignable to the"
                + " repository role. The root's id, its values and read models are other types and pass in any port."
                + " The message names the root and every port that carries it. An empty selection passes.");

    private static IEnumerable<Interface> StoreInterfaces(DcaArchitecture arch) =>
        arch.Interfaces.Where(i => i.Name != arch.Layout.StoreSuffix && IsRole(arch, i, nameof(DcaMarkers.Store)));

    private static bool HasSuffixButIsNotMarker(IType type, string suffix) =>
        type.Name.EndsWith(suffix, StringComparison.Ordinal) && type.Name != suffix && type.Name != "I" + suffix;

    private static bool IsConcreteAggregateRoot(DcaArchitecture arch, IType type) =>
        IsRole(arch, type, nameof(DcaMarkers.AggregateRoot));

    private static bool IsConcreteNonRootEntity(DcaArchitecture arch, IType type) =>
        IsRole(arch, type, nameof(DcaMarkers.Entity)) && !IsRole(arch, type, nameof(DcaMarkers.AggregateRoot));

    /// <summary>A record class, a struct (record structs are structs) — the .NET reading of Java's "record".</summary>
    internal static bool IsRecordLike(IType type) => type is Struct || type is Class { IsRecord: true };

    internal static bool IsRecord(IType type) => type is Class { IsRecord: true }
        || type is Struct && type.Members.OfType<MethodMember>().Any(m =>
            SimpleName(m) == "PrintMembers" && m.IsCompilerGenerated);

    /// <summary>Shallow shape only: inherited state is inspected, referenced contents are not.</summary>
    internal static bool IsImmutableShape(IType type) =>
        (type is Struct || type is Class { IsRecord: true } || type is Class { IsSealed: true })
        && AllMembers(type).OfType<FieldMember>().Where(f => f.IsStatic != true
            && !f.Name.Contains("k__BackingField", StringComparison.Ordinal))
            .All(f => f.Writability == Writability.ReadOnly)
        && AllMembers(type).OfType<PropertyMember>().Where(p => p.IsStatic != true)
            .All(p => p.Setter is null || p.Writability != Writability.Writable)
        && !AllMembers(type).OfType<MethodMember>().Any(m => m.IsStatic != true
            && m.MethodForm == MethodForm.Normal && SimpleName(m).StartsWith("Set", StringComparison.Ordinal)
            && m.Parameters.Any() && m.ReturnType.FullName == typeof(void).FullName);

    private static string NamespaceOf(IType type) => type.Namespace?.FullName ?? string.Empty;

    private static bool ResidesInAny(IType type, params string[] patterns) =>
        patterns.Any(p => Regex.IsMatch(NamespaceOf(type), p));

    /// <summary>
    /// Assignability by full name of the (non-generic) marker. ArchUnitNET's own check is tried first;
    /// when the type is available at runtime, reflection decides, which also sees interfaces that a
    /// base class from another assembly implements.
    /// </summary>
    private static bool IsRole(DcaArchitecture arch, IType type, string role)
    {
        if (type.IsGenericParameter)
        {
            return false;
        }

        var runtime = arch.RuntimeType(type);
        return runtime is not null ? arch.Layout.Markers.Is(role, runtime) : arch.Layout.Markers.Is(role, type);
    }

    private static IEnumerable<IMember> AllMembers(IType type) =>
        type is Class cls ? cls.MembersIncludingInherited : type.Members;

    /// <summary>
    /// Instance fields and properties of a type (inherited included), skipping compiler-generated and record
    /// plumbing. <see cref="DataMember.ElementTypes"/> holds every type the member's type involves besides itself:
    /// generic arguments from the ArchUnitNET model and, when the runtime type is available, what reflection sees
    /// in the inspected type's context — array element types, generic arguments recursively, and the concrete type a
    /// generic base class's parameter is bound to (<c>class Base&lt;T&gt; { T Value; }</c> read from
    /// <c>Order : Base&lt;Customer&gt;</c> involves <c>Customer</c>).
    /// </summary>
    private static IEnumerable<DataMember> DataMembers(DcaArchitecture arch, IType type)
    {
        var runtime = arch.RuntimeType(type);
        foreach (var member in AllMembers(type))
        {
            switch (member)
            {
                case FieldMember field when !field.IsCompilerGenerated && !field.Name.Contains("k__BackingField", StringComparison.Ordinal):
                    yield return new DataMember(field.Name, field.Type, ElementTypes(arch, runtime, field.Name, field.Type, field.GenericArguments), field.IsStatic == true);
                    break;
                case PropertyMember property when !property.IsCompilerGenerated && property.Name != "EqualityContract":
                    yield return new DataMember(property.Name, property.Type, ElementTypes(arch, runtime, property.Name, property.Type, property.GenericArguments), property.IsStatic == true);
                    break;
            }
        }
    }

    /// <summary>The instance members of <see cref="DataMembers"/>: static fields and properties carry no aggregate state.</summary>
    private static IEnumerable<DataMember> InstanceDataMembers(DcaArchitecture arch, IType type) =>
        DataMembers(arch, type).Where(m => !m.IsStatic);

    private static IReadOnlyList<IType> ElementTypes(DcaArchitecture arch, Type? runtime, string memberName, IType memberType, IEnumerable<GenericArgument> genericArguments)
    {
        var elements = new List<IType>(genericArguments.SelectMany(TypesInvolvedIn));
        var runtimeMemberType = runtime is null ? null : RuntimeMemberType(runtime, memberName);
        if (runtimeMemberType is not null)
        {
            // ArchUnitNET models an array member by its element type, so the element is an *element* here only
            // when the member really is an array or a generic instantiation - never for a plain member.
            var plain = runtimeMemberType is { IsArray: false, IsGenericType: false };
            foreach (var involved in InvolvedRuntimeTypes(runtimeMemberType))
            {
                var modelled = arch.Types.FirstOrDefault(t => t.FullName == involved.FullName);
                if (modelled is not null && !(plain && modelled.Equals(memberType)) && !elements.Contains(modelled))
                {
                    elements.Add(modelled);
                }
            }
        }

        return elements;
    }

    /// <summary>The declared type of the named instance field or property, as reflection sees it on the inspected type.</summary>
    private static Type? RuntimeMemberType(Type runtime, string memberName)
    {
        const BindingFlags own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var t = runtime; t is not null && t != typeof(object); t = t.BaseType)
        {
            var property = t.GetProperty(memberName, own);
            if (property is not null)
            {
                return property.PropertyType;
            }

            var field = t.GetField(memberName, own);
            if (field is not null)
            {
                return field.FieldType;
            }
        }

        return null;
    }

    /// <summary>A type, its array element types and its generic arguments, recursively; open type parameters excluded.</summary>
    private static IEnumerable<Type> InvolvedRuntimeTypes(Type type)
    {
        if (type.IsGenericParameter)
        {
            yield break;
        }

        if (type.IsArray)
        {
            foreach (var involved in InvolvedRuntimeTypes(type.GetElementType()!))
            {
                yield return involved;
            }

            yield break;
        }

        yield return type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                foreach (var involved in InvolvedRuntimeTypes(argument))
                {
                    yield return involved;
                }
            }
        }
    }

    private static IEnumerable<Type> RuntimeDataMemberTypes(DcaArchitecture arch, IType type)
    {
        var runtime = arch.RuntimeType(type);
        if (runtime is null)
        {
            return Enumerable.Empty<Type>();
        }

        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
        return runtime.GetProperties(all).Select(p => p.PropertyType)
            .Concat(runtime.GetFields(all).Select(f => f.FieldType))
            .Concat(BaseTypes(runtime).SelectMany(b => b.GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Select(f => f.FieldType)));
    }

    private static IEnumerable<Type> BaseTypes(Type type)
    {
        for (var b = type.BaseType; b is not null && b != typeof(object); b = b.BaseType)
        {
            yield return b;
        }
    }

    /// <summary>Every type involved in a type instance, including generic arguments recursively (Task&lt;T?&gt;, IReadOnlyList&lt;T&gt;, …).</summary>
    private static IEnumerable<IType> TypesInvolvedIn(ITypeInstance<IType> instance)
    {
        yield return instance.Type;
        foreach (var argument in instance.GenericArguments)
        {
            foreach (var involved in TypesInvolvedIn(argument))
            {
                yield return involved;
            }
        }
    }

    private static IEnumerable<IType> TypesInvolvedIn(GenericArgument argument)
    {
        yield return argument.Type;
        foreach (var nested in argument.GenericArguments)
        {
            foreach (var involved in TypesInvolvedIn(nested))
            {
                yield return involved;
            }
        }
    }

    /// <summary>
    /// Setter-like members: properties with a settable (non-init) accessor and methods named
    /// <c>Set*</c> with one parameter returning void. Record plumbing and compiler-generated members are skipped.
    /// </summary>
    private static IEnumerable<string> Setters(IType type, bool publicOnly)
    {
        foreach (var member in AllMembers(type))
        {
            switch (member)
            {
                case PropertyMember property when !property.IsCompilerGenerated && property.Setter is not null && property.Writability == Writability.Writable:
                    if (!publicOnly || property.SetterVisibility == Visibility.Public)
                    {
                        yield return property.Name;
                    }

                    break;
                case MethodMember method when method.MethodForm == MethodForm.Normal && !method.IsCompilerGenerated && IsSetterMethod(method):
                    if (!publicOnly || method.Visibility == Visibility.Public)
                    {
                        yield return SimpleName(method);
                    }

                    break;
            }
        }
    }

    /// <summary>ArchUnitNET member names carry the parameter list (<c>SaveAsync(System.String)</c>); this strips it.</summary>
    private static string SimpleName(MethodMember method)
    {
        var paren = method.Name.IndexOf('(', StringComparison.Ordinal);
        return paren < 0 ? method.Name : method.Name.Substring(0, paren);
    }

    private static bool IsSetterMethod(MethodMember method) =>
        SimpleName(method) is { Length: > 3 } name
        && name.StartsWith("Set", StringComparison.Ordinal)
        && char.IsUpper(name[3])
        && method.Parameters.Count() == 1
        && method.ReturnType.FullName == typeof(void).FullName;

    private static bool OverridesOwn(Type type, string methodName, params Type[] parameterTypes)
    {
        var method = type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, parameterTypes, null);
        return method is not null && method.DeclaringType != typeof(object) && method.DeclaringType != typeof(ValueType);
    }

    private static IArchRule NamespaceRule(
        DcaArchitecture arch,
        Func<DcaArchitecture, IEnumerable<IType>> types,
        Func<IType, bool> placed,
        string description) =>
        SelectionArchRule.ForEach(
            description,
            () => types(arch),
            t => placed(t) ? [] : [$"{t.FullName} resides in {NamespaceOf(t)}"]);

    private static string FieldDescription(IType owner, DataMember member) =>
        $"{owner.FullName} has field '{member.Name}' of type {member.Type.FullName}";

    private static string ContainsDescription(IType owner, DataMember member, IType element) =>
        $"{owner.FullName} has field '{member.Name}' containing {element.FullName}";

    private sealed record DataMember(string Name, IType Type, IReadOnlyList<IType> ElementTypes, bool IsStatic = false);
}
