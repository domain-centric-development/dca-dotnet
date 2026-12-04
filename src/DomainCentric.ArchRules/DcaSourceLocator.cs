using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace DomainCentric.ArchRules;

/// <summary>
/// Finds the source file — and for a method its line — of a type or member a violation names, from the
/// portable PDB of the assemblies under test (beside the assembly or embedded in it).
/// </summary>
/// <remarks>
/// A PDB records sequence points for method bodies, not declarations: a type maps to the document that holds
/// most of its method bodies (compiler-generated nested types count for their outer type), a method to the
/// first line of its body. A deterministic CI build maps its source roots to <c>/_/</c>, <c>/_1/</c>, …: such a
/// document is found again below the nearest directory above the assembly that holds its relative path. A type
/// without a method body, an assembly without a PDB, or a document found nowhere yields no location.
/// </remarks>
public sealed class DcaSourceLocator
{
    private static readonly Regex MappedRoot = new(@"^[/\\]_\d*[/\\](?<rest>.+)$", RegexOptions.Compiled);

    private static readonly Regex Candidate = new(@"[A-Za-z_][\w.`+]*(?:::[\w.`<>|]+)?", RegexOptions.Compiled);

    private readonly Dictionary<string, string> _typeFiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string File, int Line)> _methods = new(StringComparer.Ordinal);

    private DcaSourceLocator()
    {
    }

    /// <summary>A source location: the absolute file and, where known, the line.</summary>
    public sealed record Location(string File, int? Line);

    /// <summary>Reads the PDBs of <paramref name="assemblies"/>; an assembly without one is skipped.</summary>
    public static DcaSourceLocator For(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var locator = new DcaSourceLocator();
        foreach (var assembly in assemblies.Distinct())
        {
            if (!assembly.IsDynamic && !string.IsNullOrEmpty(assembly.Location) && File.Exists(assembly.Location))
            {
                locator.Read(assembly.Location);
            }
        }

        return locator;
    }

    /// <summary>
    /// The location of the first type or member of the assemblies that <paramref name="text"/> names, in
    /// reading order: <c>Ns.Type::Method(…)</c> gives the method's file and line, <c>Ns.Type</c> or
    /// <c>Ns.Type.Member</c> the type's file; <c>null</c> when the text names none.
    /// </summary>
    public Location? Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (Match match in Candidate.Matches(text))
        {
            var token = match.Value.TrimEnd('.');
            var separator = token.IndexOf("::", StringComparison.Ordinal);
            if (separator > 0)
            {
                var method = token[(separator + 2)..];
                var paren = method.IndexOf('(', StringComparison.Ordinal);
                var key = token[..separator] + "::" + (paren < 0 ? method : method[..paren]);
                if (_methods.TryGetValue(key, out var member))
                {
                    return new Location(member.File, member.Line);
                }

                token = token[..separator];
            }

            for (var name = token; name.Length > 0; name = name.Contains('.', StringComparison.Ordinal) ? name[..name.LastIndexOf('.')] : string.Empty)
            {
                if (_typeFiles.TryGetValue(name, out var file))
                {
                    return new Location(file, null);
                }
            }
        }

        return null;
    }

    private void Read(string assemblyPath)
    {
        try
        {
            using var stream = File.OpenRead(assemblyPath);
            using var pe = new PEReader(stream);
            var embedded = pe.ReadDebugDirectory().FirstOrDefault(e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
            MetadataReaderProvider? provider = null;
            if (embedded.DataSize > 0)
            {
                provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(embedded);
            }
            else if (!pe.TryOpenAssociatedPortablePdb(assemblyPath, path => File.Exists(path) ? File.OpenRead(path) : null, out provider, out _))
            {
                return;
            }

            using (provider)
            {
                if (provider is not null)
                {
                    Index(pe.GetMetadataReader(), provider.GetMetadataReader(), assemblyPath);
                }
            }
        }
        catch (BadImageFormatException)
        {
            // not a managed assembly, or a Windows PDB: no locations from it
        }
    }

    private void Index(MetadataReader metadata, MetadataReader pdb, string assemblyPath)
    {
        var votes = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        foreach (var typeHandle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(typeHandle);
            var owner = OwnerName(metadata, type);
            var own = FullName(metadata, type);
            foreach (var methodHandle in type.GetMethods())
            {
                var point = pdb.GetMethodDebugInformation(MetadataTokens.MethodDebugInformationHandle(MetadataTokens.GetRowNumber(methodHandle)))
                    .GetSequencePoints()
                    .Where(p => !p.IsHidden && !p.Document.IsNil)
                    .Cast<SequencePoint?>()
                    .FirstOrDefault();
                if (point is not { } first)
                {
                    continue;
                }

                var file = OnThisMachine(pdb.GetString(pdb.GetDocument(first.Document).Name), assemblyPath);
                if (file is null)
                {
                    continue;
                }

                var name = metadata.GetString(metadata.GetMethodDefinition(methodHandle).Name);
                _methods.TryAdd(own + "::" + name, (file, first.StartLine));
                if (!votes.TryGetValue(owner, out var files))
                {
                    votes[owner] = files = new Dictionary<string, int>(StringComparer.Ordinal);
                }

                files[file] = files.GetValueOrDefault(file) + 1;
            }
        }

        foreach (var (type, files) in votes)
        {
            _typeFiles.TryAdd(type, files.OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.Ordinal).First().Key);
        }
    }

    /// <summary>
    /// <paramref name="document"/> as a file on this machine: as recorded, or — for a source root a deterministic
    /// build mapped to <c>/_/</c> — its relative path below the nearest directory above <paramref name="assemblyPath"/>
    /// that holds it; <c>null</c> when it is found nowhere.
    /// </summary>
    private static string? OnThisMachine(string document, string assemblyPath)
    {
        if (File.Exists(document))
        {
            return document;
        }

        var mapped = MappedRoot.Match(document);
        if (!mapped.Success)
        {
            return null;
        }

        var relative = mapped.Groups["rest"].Value.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        for (var dir = Path.GetDirectoryName(Path.GetFullPath(assemblyPath)); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            var candidate = Path.Combine(dir, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>The type a method body belongs to in the source: the outermost type that is not compiler-generated.</summary>
    private static string OwnerName(MetadataReader metadata, TypeDefinition type)
    {
        var current = type;
        while (metadata.GetString(current.Name).StartsWith('<') && !current.GetDeclaringType().IsNil)
        {
            current = metadata.GetTypeDefinition(current.GetDeclaringType());
        }

        return FullName(metadata, current);
    }

    private static string FullName(MetadataReader metadata, TypeDefinition type)
    {
        var name = metadata.GetString(type.Name);
        var declaring = type.GetDeclaringType();
        if (!declaring.IsNil)
        {
            return FullName(metadata, metadata.GetTypeDefinition(declaring)) + "+" + name;
        }

        var ns = metadata.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }
}
