using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace DomainCentric.ArchRules.Rules;

/// <summary>
/// Onion Architecture rules: the domain is the innermost layer — it depends on nothing but itself,
/// the building-blocks markers and a short allow-list of third-party namespaces.
/// </summary>
public sealed class OnionRules : IDcaRuleSet
{
    /// <summary>Java rules of this set that have no .NET reading (none).</summary>
    public static readonly IReadOnlyDictionary<string, DcaRules.NotApplicableRule> NotApplicable = new Dictionary<string, DcaRules.NotApplicableRule>();

    public OnionRules(DcaLayout layout)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        Rules = new List<IDcaRule>
        {
            DomainMustNotAccessApplication(),
            DomainMustBeFrameworkIndependent(),
            DomainModelsMustNotHaveFrameworkAttributes(),
            DomainLayerMustStaySynchronous(),
            DomainReachesNothingOutsideTheProcess(),
            DomainSplitsNoTextIntoLines(),
        }.AsReadOnly();
    }

    public string Name => "onion";

    public IReadOnlyList<IDcaRule> Rules { get; }

    /// <summary>The layout this rule set was built for.</summary>
    public DcaLayout Layout { get; }

    public IDcaRule DomainMustNotAccessApplication() =>
        DcaRule.Of(
            "DCA-ONI-001",
            "Domain must not access Application Services (Onion Architecture - Domain is innermost layer)",
            "Domain is the innermost layer in onion architecture and should not depend on application services",
            arch => Types().That().FollowCustomPredicate(arch.InDomain, "are in the domain layer")
                .Should().NotDependOnAnyTypesThat().FollowCustomPredicate(arch.InApplication, "are in the application layer"))
            .Selecting(
                "Types whose namespace lies under <Module>.Domain of every module root - "
                + "declared bounded contexts, the shared kernel when it owns a domain layer, "
                + "and undeclared modules alike, at any depth below the root namespace.")
            .Checking(
                "No dependency on a type whose namespace lies under <Module>.Application of "
                + "any module root, the module's own included. Dependencies on adapters or "
                + "infrastructure are covered by other rules, not this one; an empty selection "
                + "passes.");

    /// <summary>
    /// Domain types may depend only on domain namespaces (matched by pattern, which also covers the
    /// shared kernel's domain), the building blocks and the layout's third-party allow-list.
    /// </summary>
    public IDcaRule DomainMustBeFrameworkIndependent()
    {
        const string title =
            "The Domain Model should be framework independent and should not use 3rd party libraries when possible";
        const string rationale = "Domain should be framework-independent (Dependency Inversion Principle)";
        return DcaRule.Of(
            "DCA-ONI-002",
            title,
            rationale,
            arch =>
            {
                // The layout's allow-list may name the whole building-blocks namespace (the default does, so
                // that attribute rules accept every marker); for *dependencies* only the namespaces the
                // configured vocabulary declares its domain-facing roles in belong in the domain - the
                // application-layer roles, the strategic attributes and the input ports do not. Derived from
                // the roles rather than hard-wired, so a project that points the roles at its own markers is
                // not reported as depending on a foreign library inside its own domain.
                var allowedPrefixes = Layout.ThirdPartyNamespacesAllowedInDomain
                    .Where(p => !DcaLayout.IsBelow(p, DcaLayout.BuildingBlocksNamespace))
                    .Concat(Layout.Markers.DeclaringNamespacesOf(DcaMarkers.DomainFacingRoles))
                    .ToList();
                bool Allowed(IType target) =>
                    arch.InDomain(target) || allowedPrefixes.Any(p => DcaLayout.IsBelow(target.Namespace.FullName, p));

                return SelectionArchRule.ForEach(
                    "types in the domain should depend only on the domain and the allowed namespaces",
                    () => arch.Types.Where(t => t.Namespace is not null && arch.InDomain(t)),
                    t => t.Dependencies
                        .Select(d => d.Target)
                        .Where(target => target.Namespace is not null && !string.IsNullOrEmpty(target.Namespace.FullName))
                        .Where(target => !Allowed(target))
                        .Select(target => $"{t.FullName} depends on {target.FullName}"));
            })
            .Selecting(
                "Types below the root namespace whose namespace lies under <Module>.Domain of "
                + "every module root; the building-blocks types themselves are not selected.")
            .Checking(
                "Every dependency whose target has a namespace points into one of those same "
                + "domain namespaces or below an allowed prefix: the layout's third-party "
                + "allow-list (by default System only - a logging, validation or utility library "
                + "is a project decision, added with WithThirdPartyNamespacesAllowedInDomain) and "
                + "the namespaces the configured marker "
                + "vocabulary declares its domain-facing roles in - the tactical roles and the "
                + "outgoing ports, which for the default vocabulary are Ddd.Tactical and "
                + "Hexagonal.Ports.Out. The vocabulary's own namespaces are on the list because "
                + "they are derived from the roles, so pointing a role at another library's type "
                + "does not make that library a reported dependency. A building-blocks entry in "
                + "the allow-list is ignored here, so the strategic attributes, the "
                + "application-layer roles and the input ports are not allowed in the domain. The "
                + "shared kernel is not on the list either, unless it is a module root with a "
                + "Domain layer of its own. A dependency on any other namespace is reported, each "
                + "distinct pair once.");
    }

    /// <summary>Domain-model metadata is classified by configured prohibited roles.</summary>
    public IDcaRule DomainModelsMustNotHaveFrameworkAttributes() =>
        DcaRule.Check("DCA-ONI-003", "Domain models must not carry prohibited framework metadata",
            "Domain metadata does not configure infrastructure concerns",
            arch => DomainMetadata.Check(arch, "DCA-ONI-003"))
        .Selecting("Domain.Model types except events, services, factories and specifications, which have exclusive ADV ownership.")
        .Checking("Configured attribute namespaces (and the explicit persistence attribute type names) classify an attribute or any base attribute type. Types prohibit container, persistence and transaction roles; fields and properties prohibit injection and persistence; methods prohibit transaction and injection; constructors prohibit injection. Unclassified metadata is allowed by this check, not proven harmless: the default preset classifies its configured persistence namespaces, the key/timestamp/concurrency attribute types and keyed-service injection; mappings of other persistence libraries need a preset extension. The container role is empty in both shipped presets: .NET registers services in code, not through an attribute, so the half of this rule that does the most work in Java - a container stereotype on a domain type - selects nothing here until a project names its own. Missing runtime types are skipped; wiring is not established.");

    /// <summary>
    /// DCA-ONI-004 (experimental). The domain layer names none of the configured asynchronous types
    /// (<see cref="DcaLayout.WithAsynchronousTypes"/>).
    /// </summary>
    public static IDcaRule DomainLayerMustStaySynchronous() =>
        DcaRule.Of(
            "DCA-ONI-004",
            "Domain layer must stay synchronous",
            "Asynchrony is an I/O concern of ports and adapters; a synchronous domain model stays"
                + " testable, deterministic and free of sync-over-async hazards",
            arch => SelectionArchRule.ForEach(
                "types in the domain layer should not depend on an asynchronous type",
                () => arch.Types.Where(arch.InDomain),
                type =>
                {
                    var asynchronous = type.Dependencies
                        .Select(d => d.Target.FullName)
                        .Where(name => IsOrIsNestedIn(name, arch.Layout.AsynchronousTypes))
                        .Distinct()
                        .OrderBy(n => n, StringComparer.Ordinal)
                        .ToList();
                    return asynchronous.Count > 0
                        ? [$"{type.FullName} depends on {string.Join(", ", asynchronous)}"]
                        : (IEnumerable<string>)[];
                }))
        .Experimental()
        .Selecting("Types the layout places in the domain layer of every module root.")
        .Checking(
            "No dependency on one of the configured asynchronous types, on a type nested in one or"
                + " on a generic form of one - in a signature, a field, an annotation or a method"
                + " body. The default names the platform's standard asynchronous types; other"
                + " awaitables, asynchronous sequences and a library's own reactive types are not"
                + " checked unless the layout setting for asynchronous types names them. The"
                + " application and adapter layers are not selected. An empty list checks nothing;"
                + " an empty selection passes.",
            "Move the awaiting code into a use case or adapter and pass plain values into the domain.");

    /// <summary>
    /// DCA-ONI-005 (experimental). The domain uses none of the platform's ways out of the process: file system, network,
    /// processes, environment, console, system clock.
    /// </summary>
    public static IDcaRule DomainReachesNothingOutsideTheProcess() =>
        DcaRule.Of(
            "DCA-ONI-005",
            "The domain reaches nothing outside the process",
            "DCA-ONI-002 keeps frameworks out of the domain but lets the platform library in, and the platform library"
                + " is where files, paths, sockets, processes, the environment and the system clock are. A domain that"
                + " reads a file, asks the environment or the clock depends on the machine it runs on: it is neither"
                + " deterministic nor testable without that machine. Time and the outside reach the domain through a port"
                + " or as a value",
            arch => SelectionArchRule.ForEach(
                "types in the domain layer should reach nothing outside the process",
                () => arch.Types.Where(arch.InDomain),
                type =>
                {
                    var runtime = arch.RuntimeType(type);
                    var units = runtime is null ? [] : OwnUnits(runtime).ToList();
                    var outside = type.Dependencies
                        .Select(d => d.Target)
                        .Where(target => IsOutsideType(target.FullName, Resolve(target)))
                        .Select(target => target.FullName)
                        .Concat(units.SelectMany(IntraClassCalls.IlInstructions).SelectMany(i => TypesOf(i.Operand))
                            .SelectMany(Parts)
                            .Where(t => IsOutsideType(t.FullName ?? t.Name, t))
                            .Select(t => $"{t.Namespace}.{t.Name}".Replace('+', '.')))
                        .Select(name => name.Split('<')[0])
                        .Distinct()
                        .OrderBy(n => n, StringComparer.Ordinal)
                        .ToList();
                    var clock = units.SelectMany(IntraClassCalls.IlCalls)
                        .Where(ReadsTheSystemClock)
                        .Select(m => $"{m.DeclaringType!.FullName}.{m.Name["get_".Length..]}")
                        .Distinct()
                        .OrderBy(n => n, StringComparer.Ordinal)
                        .ToList();
                    var lines = new List<string>();
                    if (outside.Count > 0)
                    {
                        lines.Add($"{type.FullName} depends on {string.Join(", ", outside)}");
                    }

                    if (clock.Count > 0)
                    {
                        lines.Add($"{type.FullName} reads the system clock through {string.Join(", ", clock)}");
                    }

                    return lines;
                }))
        .Experimental()
        .Selecting("Types the layout places in the domain layer of every module root, the shared kernel's domain included.")
        .Checking(
            "No dependency - in a signature, a field, an attribute or a method body, lambdas and async methods included -"
                + " on a type of the platform's file system, network, processes, environment or console: a System.IO type"
                + " named File* or Directory*, System.IO.Path, DriveInfo, StreamReader, StreamWriter and RandomAccess, a"
                + " type assignable to System.IO.IOException, any type in System.IO.Pipes.., System.IO.MemoryMappedFiles..,"
                + " System.IO.IsolatedStorage.., System.IO.Enumeration.. or System.Net.., System.Diagnostics.Process,"
                + " ProcessStartInfo and Stopwatch, System.Environment and System.Console, nested types and generic"
                + " arguments included. System.Uri is a value and passes. And no read of DateTime.Now, DateTime.UtcNow,"
                + " DateTime.Today, DateTimeOffset.Now or DateTimeOffset.UtcNow - a TimeProvider handed in passes. A"
                + " Stream, TextReader or TextWriter handed in, in-memory streams and readers over a string (MemoryStream,"
                + " StringReader, StringWriter) and a date or an instant held as a value pass. The application and"
                + " adapter layers are not selected. An empty selection passes.",
            "hand the domain the value it needs - the instant, the setting, the content - or let it ask through an output"
                + " port the adapter implements");

    /// <summary>
    /// DCA-ONI-006 (experimental, heuristic). The domain calls none of the platform's methods that split text into
    /// lines: reading a document line by line is the format's grammar, the adapter's work.
    /// </summary>
    public static IDcaRule DomainSplitsNoTextIntoLines() =>
        DcaRule.Of(
            "DCA-ONI-006",
            "The domain does not split text into lines (heuristic)",
            "Splitting text into lines is reading a document - the grammar of a file format, the work of the adapter"
                + " that reads the medium and hands the domain its model. A domain that splits lines holds the document's"
                + " text instead of the model, and every change of the format reaches it. A value object that parses its"
                + " own short notation splits nothing into lines and passes",
            arch => SelectionArchRule.ForEach(
                "types in the domain layer should not split text into lines",
                () => arch.Types.Where(arch.InDomain),
                type =>
                {
                    var runtime = arch.RuntimeType(type);
                    var splits = runtime is null
                        ? []
                        : OwnUnits(runtime).SelectMany(IntraClassCalls.IlCalls)
                            .Where(SplitsIntoLines)
                            .Select(m => $"{m.DeclaringType!.FullName}.{m.Name}")
                            .Distinct()
                            .OrderBy(n => n, StringComparer.Ordinal)
                            .ToList();
                    return splits.Count > 0
                        ? [$"{type.FullName} splits text into lines through {string.Join(", ", splits)}"]
                        : (IEnumerable<string>)[];
                }))
        .Experimental()
        .Selecting("Types the layout places in the domain layer of every module root, the shared kernel's domain included.")
        .Checking(
            "A heuristic over the calls, lambdas and async methods included. No call of ReadLine or ReadLineAsync on a"
                + " System.IO.TextReader or a type derived from it (StringReader and StreamReader included), of"
                + " System.Console.ReadLine, of System.IO.File.ReadLines, ReadAllLines or their async forms, or of"
                + " MemoryExtensions.EnumerateLines. String.Split and Regex.Split are not reported whatever they split on:"
                + " the IL carries the call but not, reliably, the separator it is handed, so this reading is narrower"
                + " than one over the source - a split on a line break, a tab or Environment.NewLine passes here and is"
                + " for the review. Reading a file line by line is also reported by DCA-ONI-005. The application and"
                + " adapter layers are not selected. An empty selection passes.",
            "let the adapter read the document and hand the domain the model it describes");

    /// <summary>The methods of a type and of the compiler-generated types nested in it (closures, state machines).</summary>
    private static IEnumerable<MethodBase> OwnUnits(Type type) =>
        IntraClassCalls.UnitsOf(type).Where(u => u.DeclaringType == type || IsCompilerGeneratedIn(u.DeclaringType, type));

    private static bool IsCompilerGeneratedIn(Type? nested, Type owner)
    {
        for (var t = nested; t is not null && t != owner; t = t.DeclaringType)
        {
            if (!t.Name.StartsWith('<'))
            {
                return false;
            }
        }

        return nested is not null;
    }

    /// <summary>The types an IL operand names: a type, a method's declaring type, a field's declaring and field type.</summary>
    private static IEnumerable<Type> TypesOf(object? operand) => operand switch
    {
        Type type => [type],
        MethodBase { DeclaringType: { } declaring } => [declaring],
        FieldInfo { DeclaringType: { } declaring } field => [declaring, field.FieldType],
        _ => [],
    };

    /// <summary>A type with its array, by-ref and pointer elements and its generic arguments, at any depth.</summary>
    private static IEnumerable<Type> Parts(Type type)
    {
        if (type.HasElementType)
        {
            return Parts(type.GetElementType()!);
        }

        return type.IsGenericType
            ? new[] { type }.Concat(type.GetGenericArguments().SelectMany(Parts))
            : type.IsGenericParameter ? [] : [type];
    }

    private static Type? Resolve(IType type)
    {
        try
        {
            return type.Assembly?.FullName is { } assembly ? Type.GetType($"{type.FullName}, {assembly}", throwOnError: false) : null;
        }
        catch (Exception e) when (e is ArgumentException or System.IO.FileLoadException or BadImageFormatException)
        {
            return null;
        }
    }

    private static readonly string[] OutsideIoTypes = { "Path", "DriveInfo", "StreamReader", "StreamWriter", "RandomAccess" };

    private static readonly string[] OutsideIoNamespaces =
    {
        "System.IO.Pipes", "System.IO.MemoryMappedFiles", "System.IO.IsolatedStorage", "System.IO.Enumeration", "System.Net",
    };

    private static readonly string[] OutsideSystemTypes =
    {
        "System.Diagnostics.Process", "System.Diagnostics.ProcessStartInfo", "System.Diagnostics.Stopwatch",
        "System.Environment", "System.Console",
    };

    /// <summary>
    /// A type of the platform's file system, network, processes, environment or console, by its full name - the
    /// generic arity and the nesting stripped - and, where the runtime type is known, by its I/O-failure base type.
    /// </summary>
    internal static bool IsOutsideType(string fullName, Type? runtime)
    {
        if (runtime is not null && typeof(System.IO.IOException).IsAssignableFrom(runtime))
        {
            return true;
        }

        var topLevel = fullName.Split('<', '`', '+', '[')[0];
        var dot = topLevel.LastIndexOf('.');
        var ns = dot > 0 ? topLevel[..dot] : string.Empty;
        var name = topLevel[(dot + 1)..];
        return (ns == "System.IO"
                && (name.StartsWith("File", StringComparison.Ordinal) || name.StartsWith("Directory", StringComparison.Ordinal)
                    || name == "IOException" || OutsideIoTypes.Contains(name)))
            || OutsideIoNamespaces.Any(root => DcaLayout.IsBelow(ns, root))
            || OutsideSystemTypes.Contains(topLevel);
    }

    /// <summary>A read of the system clock: the static now-properties of the platform's date and time types.</summary>
    private static bool ReadsTheSystemClock(MethodBase method) =>
        (method.DeclaringType == typeof(DateTime) && method.Name is "get_Now" or "get_UtcNow" or "get_Today")
        || (method.DeclaringType == typeof(DateTimeOffset) && method.Name is "get_Now" or "get_UtcNow");

    /// <summary>A call that splits text into lines.</summary>
    private static bool SplitsIntoLines(MethodBase method) =>
        method.DeclaringType is { } owner
        && ((typeof(System.IO.TextReader).IsAssignableFrom(owner) && method.Name is "ReadLine" or "ReadLineAsync")
            || (owner == typeof(Console) && method.Name == "ReadLine")
            || (owner == typeof(System.IO.File) && method.Name is "ReadLines" or "ReadAllLines" or "ReadLinesAsync" or "ReadAllLinesAsync")
            || (owner == typeof(MemoryExtensions) && method.Name == "EnumerateLines"));

    /// <summary>The type itself, a generic form of it or a type nested in it.</summary>
    private static bool IsOrIsNestedIn(string fullName, IReadOnlyList<string> types) =>
        types.Any(t => fullName == t
            || fullName.StartsWith(t + "`", StringComparison.Ordinal)
            || fullName.StartsWith(t + "+", StringComparison.Ordinal));
}
