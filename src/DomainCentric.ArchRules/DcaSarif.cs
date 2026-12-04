using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DomainCentric.ArchRules;

/// <summary>
/// Writes one run of the rule suite as a SARIF 2.1.0 file: every rule of the catalog with its state in the run,
/// one result per violation with its source location. The shape is the rule suite's output contract, the same
/// in every language.
/// </summary>
public static class DcaSarif
{
    /// <summary>The configured output path, relative to the start directory unless absolute.</summary>
    public const string PathKey = "dca.sarif.path";

    /// <summary>The configured project root, relative to the start directory unless absolute.</summary>
    public const string RootKey = "dca.sarif.root";

    /// <summary><c>false</c> switches writing off.</summary>
    public const string EnabledKey = "dca.sarif.enabled";

    /// <summary>A path to write to, or <c>off</c>; beats every file setting.</summary>
    public const string PathVariable = "DCA_SARIF";

    /// <summary>The project root; beats every file setting.</summary>
    public const string RootVariable = "DCA_SARIF_ROOT";

    /// <summary>The default output path, relative to the test project directory.</summary>
    public const string DefaultPath = "TestResults/dca/rules.sarif";

    /// <summary>The tool name, the same string as <c>library</c> in <c>rules.json</c>.</summary>
    public const string ToolName = "DomainCentric.ArchRules";

    private const string RootBase = "PROJECTROOT";

    /// <summary>
    /// The directory a run starts in: the nearest directory at or above <paramref name="baseDirectory"/> that
    /// holds a <c>*.csproj</c> — the test project — else <paramref name="baseDirectory"/> itself.
    /// </summary>
    public static string StartDirectory(string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);
        for (var dir = new DirectoryInfo(baseDirectory); dir is not null; dir = dir.Parent)
        {
            if (dir.EnumerateFiles("*.csproj").Any())
            {
                return dir.FullName;
            }
        }

        return Path.GetFullPath(baseDirectory);
    }

    /// <summary>
    /// The file to write, or <c>null</c> when writing is off: <c>DCA_SARIF</c> (a path or <c>off</c>), else
    /// <see cref="EnabledKey"/> and <see cref="PathKey"/>, else <see cref="DefaultPath"/> — relative paths
    /// resolved against <paramref name="startDirectory"/>.
    /// </summary>
    public static string? TargetFile(string startDirectory, IReadOnlyDictionary<string, string> properties, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(environment);
        var variable = environment(PathVariable);
        if (!string.IsNullOrWhiteSpace(variable))
        {
            return variable.Trim().Equals("off", StringComparison.OrdinalIgnoreCase)
                ? null
                : Path.GetFullPath(variable.Trim(), startDirectory);
        }

        if (properties.TryGetValue(EnabledKey, out var enabled) && enabled.Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = properties.TryGetValue(PathKey, out var configured) && !string.IsNullOrWhiteSpace(configured) ? configured.Trim() : DefaultPath;
        return Path.GetFullPath(path, startDirectory);
    }

    /// <summary>
    /// The project root: <c>DCA_SARIF_ROOT</c>, else <see cref="RootKey"/>, else the nearest directory at or
    /// above <paramref name="startDirectory"/> holding <c>.git</c>, else <paramref name="startDirectory"/>.
    /// </summary>
    public static string ProjectRoot(string startDirectory, IReadOnlyDictionary<string, string> properties, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(environment);
        var configured = environment(RootVariable);
        if (string.IsNullOrWhiteSpace(configured) && properties.TryGetValue(RootKey, out var fromFile))
        {
            configured = fromFile;
        }

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured.Trim(), startDirectory);
        }

        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return dir.FullName;
            }
        }

        return Path.GetFullPath(startDirectory);
    }

    /// <summary>Renders the run and replaces <paramref name="file"/>, creating its directory.</summary>
    public static void Write(string file, DcaSarifRun run)
    {
        ArgumentNullException.ThrowIfNull(file);
        var directory = Path.GetDirectoryName(Path.GetFullPath(file));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(file, Render(run) + "\n");
    }

    /// <summary>The SARIF document of <paramref name="run"/>.</summary>
    public static string Render(DcaSarifRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var selection = run.Selection;
        var effective = run.EffectiveRules.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var catalog = Catalog();
        foreach (var custom in run.EffectiveRules.Where(r => catalog.All(e => e.Id != r.Id)))
        {
            catalog.Add(new Entry(null, custom.Id, custom.Title, custom.Rationale, Status(custom), custom.Maturity, null));
        }

        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var descriptors = new JsonArray();
        var overrides = new JsonArray();
        for (var i = 0; i < catalog.Count; i++)
        {
            var entry = catalog[i];
            index[entry.Id] = i;
            var defaultEnabled = entry.Status != "n/a" && entry.Maturity != DcaRuleMaturity.Experimental;
            var defaultLevel = entry.Status == "informational" ? "note" : "error";
            var severity = selection.SeverityOf(entry.Id);
            string state;
            bool enabled;
            var level = defaultLevel;
            if (entry.Status == "n/a")
            {
                state = "not-applicable";
                enabled = false;
            }
            else if (effective.ContainsKey(entry.Id) && severity != DcaSeverity.Off)
            {
                state = "enabled";
                enabled = true;
                if (severity == DcaSeverity.Warn && entry.Status != "informational")
                {
                    level = "warning";
                }
            }
            else if (entry.Maturity == DcaRuleMaturity.Experimental && !selection.IncludesExperimental
                     && entry.Set is not null && selection.Includes(entry.Set, entry.Id))
            {
                state = "experimental-off";
                enabled = false;
            }
            else
            {
                state = "disabled";
                enabled = false;
            }

            var properties = new JsonObject();
            if (entry.Set is not null)
            {
                properties["set"] = entry.Set;
            }

            if (entry.Maturity is { } maturity)
            {
                properties["maturity"] = maturity == DcaRuleMaturity.Experimental ? "experimental" : "released";
            }

            properties["status"] = entry.Status;
            properties["state"] = state;
            var reason = entry.Status == "n/a" ? entry.Reason : selection.ReasonFor(entry.Id);
            if (reason is not null && (state != "enabled" || level != defaultLevel))
            {
                properties["reason"] = reason;
            }

            descriptors.Add(new JsonObject
            {
                ["id"] = entry.Id,
                ["shortDescription"] = new JsonObject { ["text"] = entry.Title },
                ["fullDescription"] = new JsonObject { ["text"] = entry.Rationale },
                ["defaultConfiguration"] = new JsonObject { ["enabled"] = defaultEnabled, ["level"] = defaultLevel },
                ["properties"] = properties,
            });

            if (enabled != defaultEnabled || level != defaultLevel)
            {
                var configuration = new JsonObject();
                if (enabled != defaultEnabled)
                {
                    configuration["enabled"] = enabled;
                }

                if (level != defaultLevel)
                {
                    configuration["level"] = level;
                }

                overrides.Add(new JsonObject
                {
                    ["descriptor"] = new JsonObject { ["id"] = entry.Id, ["index"] = i },
                    ["configuration"] = configuration,
                });
            }
        }

        var locator = DcaSourceLocator.For(run.Assemblies);
        var root = Path.GetFullPath(run.ProjectRoot);
        var results = new JsonArray();
        foreach (var outcome in run.Outcomes)
        {
            var informational = effective.TryGetValue(outcome.RuleId, out var rule) && rule.Kind == DcaRuleKind.Informational;
            var resultLevel = outcome.Status switch
            {
                DcaRuleStatus.Failed => "error",
                DcaRuleStatus.Warned => "warning",
                DcaRuleStatus.Passed when informational => "note",
                _ => null,
            };
            if (resultLevel is null)
            {
                continue;
            }

            foreach (var violation in outcome.Violations)
            {
                var result = new JsonObject
                {
                    ["ruleId"] = outcome.RuleId,
                    ["ruleIndex"] = index.TryGetValue(outcome.RuleId, out var at) ? at : -1,
                    ["level"] = resultLevel,
                    ["message"] = new JsonObject { ["text"] = violation },
                };
                if (locator.Find(violation) is { } location)
                {
                    var physical = new JsonObject
                    {
                        ["artifactLocation"] = new JsonObject
                        {
                            ["uri"] = Path.GetRelativePath(root, location.File).Replace('\\', '/'),
                            ["uriBaseId"] = RootBase,
                        },
                    };
                    if (location.Line is { } line)
                    {
                        physical["region"] = new JsonObject { ["startLine"] = line };
                    }

                    result["locations"] = new JsonArray(new JsonObject { ["physicalLocation"] = physical });
                }

                results.Add(result);
            }
        }

        var document = new JsonObject
        {
            ["$schema"] = "https://json.schemastore.org/sarif-2.1.0.json",
            ["version"] = "2.1.0",
            ["runs"] = new JsonArray(new JsonObject
            {
                ["tool"] = new JsonObject
                {
                    ["driver"] = new JsonObject
                    {
                        ["name"] = ToolName,
                        ["version"] = LibraryVersion(),
                        ["rules"] = descriptors,
                    },
                },
                ["originalUriBaseIds"] = new JsonObject
                {
                    [RootBase] = new JsonObject { ["uri"] = new Uri(root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar).AbsoluteUri },
                },
                ["invocations"] = new JsonArray(new JsonObject
                {
                    ["executionSuccessful"] = true,
                    ["ruleConfigurationOverrides"] = overrides,
                }),
                ["results"] = results,
            }),
        };
        return document.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>The library version as <c>rules.json</c> records it: the informational version without build metadata.</summary>
    public static string LibraryVersion()
    {
        var version = typeof(DcaSarif).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(DcaSarif).Assembly.GetName().Version?.ToString()
            ?? "unspecified";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    private static string Status(IDcaRule rule) => rule.Kind == DcaRuleKind.Informational ? "informational" : "enforced";

    /// <summary>The catalog in the order of <c>rules.json</c>: by set, then by id, not-applicable ids among them.</summary>
    private static List<Entry> Catalog()
    {
        var sets = DcaRules.RuleSets(DcaLayout.ForRootNamespace("Catalog"));
        var entries = new List<Entry>();
        foreach (var set in sets)
        {
            entries.AddRange(set.Rules.Select(r => new Entry(set.Name, r.Id, r.Title, r.Rationale, Status(r), r.Maturity, null)));
            if (set.GetType().GetField("NotApplicable", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is IEnumerable pairs)
            {
                foreach (var pair in pairs)
                {
                    var id = pair.GetType().GetProperty("Key")!.GetValue(pair)!.ToString()!;
                    var rule = (DcaRules.NotApplicableRule)pair.GetType().GetProperty("Value")!.GetValue(pair)!;
                    entries.Add(new Entry(set.Name, id, rule.Title, rule.Reason, "n/a", null, rule.Reason));
                }
            }
        }

        var order = sets.Select(s => s.Name).ToList();
        return entries.OrderBy(e => order.IndexOf(e.Set!)).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
    }

    private sealed record Entry(string? Set, string Id, string Title, string Rationale, string Status, DcaRuleMaturity? Maturity, string? Reason);
}

/// <summary>What one run of the rule suite checked and found — the input of <see cref="DcaSarif"/>.</summary>
/// <param name="Selection">The selection the run applied.</param>
/// <param name="EffectiveRules">The rules the run evaluated (a rule switched off among them, with its severity).</param>
/// <param name="Outcomes">The outcome of every rule that was evaluated.</param>
/// <param name="Assemblies">The assemblies under test, whose PDBs locate the violations.</param>
/// <param name="ProjectRoot">The directory artifact URIs are relative to.</param>
public sealed record DcaSarifRun(
    DcaRuleSelection Selection,
    IReadOnlyList<IDcaRule> EffectiveRules,
    IReadOnlyList<DcaRuleOutcome> Outcomes,
    IReadOnlyList<Assembly> Assemblies,
    string ProjectRoot);
