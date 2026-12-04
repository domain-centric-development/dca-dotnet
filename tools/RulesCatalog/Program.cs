// Renders the DCA rule catalog of DomainCentric.ArchRules to rules.json and RULES.md — the same
// shape dca-archunit's `rulesCatalog` Gradle task produces (id, title, rationale, selects, checks, status,
// maturity, freezable), so the
// knowledge catalog can merge both.
//
//   dotnet run --project tools/RulesCatalog -- <repo-root>
using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DomainCentric.ArchRules;

var root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var layout = DcaLayout.ForRootNamespace("Catalog");
var ruleSets = DcaRules.RuleSets(layout);

var entries = new List<Entry>();
foreach (var set in ruleSets)
{
    foreach (var rule in set.Rules)
    {
        entries.Add(new Entry(set.Name, rule.Id, rule.Title, rule.Rationale, rule.Selects, rule.Checks, rule.Kind == DcaRuleKind.Informational ? "informational" : "enforced", null, rule.Maturity == DcaRuleMaturity.Experimental ? "experimental" : "released", rule.Freezable));
    }

    foreach (var (id, title, reason) in NotApplicable(set))
    {
        entries.Add(new Entry(set.Name, id, title, reason, "", "", "n/a", reason, null, false));
    }
}

entries = entries.OrderBy(e => ruleSets.ToList().FindIndex(s => s.Name == e.Set)).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();

// The catalog records which release its rule texts belong to, so that a consumer of rules.json — the
// knowledge catalog, an agent, a rendered rule list — can tell which version a text came from. Taken
// from the DomainCentric.ArchRules assembly that produced the entries, never typed in here.
var libraryVersion =
    typeof(DcaRules).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
    ?? typeof(DcaRules).Assembly.GetName().Version?.ToString()
    ?? "unspecified";
if (libraryVersion.Contains('+', StringComparison.Ordinal))
{
    libraryVersion = libraryVersion[..libraryVersion.IndexOf('+', StringComparison.Ordinal)];
}

var json = JsonSerializer.Serialize(
    new
    {
        library = "DomainCentric.ArchRules",
        version = libraryVersion,
        rules = entries.Select(e => e.Status != "n/a"
        ? (object)new { set = e.Set, id = e.Id, title = e.Title, rationale = e.Rationale, selects = e.Selects, checks = e.Checks, implementation = "dotnet", status = e.Status, maturity = e.Maturity, freezable = e.Freezable }
        : new { set = e.Set, id = e.Id, title = e.Title, status = "n/a", reason = e.Reason }),
        retired = DcaRules.Retired().OrderBy(e => e.Key).Select(e => new { id = e.Key, reason = e.Value.Reason, replacement = e.Value.Replacement, since = e.Value.Since })
    },
    new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
File.WriteAllText(Path.Combine(root, "rules.json"), json + "\n");

var md = new StringBuilder();
var ported = entries.Count(e => e.Status != "n/a");
var informational = entries.Count(e => e.Status == "informational");
var enforced = ported - informational;
var na = entries.Count(e => e.Status == "n/a");
var experimental = entries.Count(e => e.Maturity == "experimental");
md.Append("# DCA rule catalog (.NET)\n\n");
md.Append($"Generated from `DomainCentric.ArchRules` — do not edit. {enforced} enforced, {informational} informational{(experimental > 0 ? $" ({experimental} of them experimental)" : "")}, {DcaRules.Retired().Count} retired in {ruleSets.Count} sets; {na} Java rules not applicable in .NET.\n\n");
foreach (var set in ruleSets)
{
    md.Append($"## `{set.Name}`\n\n| Id | Rule | Rationale | Selects | Checks |\n|----|------|-----------|---------|--------|\n");
    foreach (var e in entries.Where(e => e.Set == set.Name && e.Status != "n/a"))
    {
        md.Append($"| `{e.Id}` | {Cell(e.Title)} ({e.Status}{(e.Maturity == "experimental" ? ", experimental" : "")}) | {Cell(e.Rationale)} | {Cell(e.Selects)} | {Cell(e.Checks)} |\n");
    }

    var skipped = entries.Where(e => e.Set == set.Name && e.Status == "n/a").ToList();
    if (skipped.Count > 0)
    {
        md.Append("\nNot applicable in .NET:\n\n");
        foreach (var e in skipped)
        {
            md.Append($"- `{e.Id}` — {e.Reason}\n");
        }
    }

    md.Append('\n');
}

md.Append("## Retired identities\n\n");
foreach (var (id, value) in DcaRules.Retired().OrderBy(e => e.Key))
{
    md.Append($"- `{id}` — {value.Reason}; replacement: {value.Replacement}; since {value.Since}\n");
}

File.WriteAllText(Path.Combine(root, "RULES.md"), md.ToString());
Console.WriteLine($"{enforced} enforced, {informational} informational, {DcaRules.Retired().Count} retired, {na} n/a → rules.json, RULES.md");

static string Cell(string s) => s.Replace("|", "\\|").Replace("\n", " ");

static IEnumerable<(string, string, string)> NotApplicable(IDcaRuleSet set)
{
    var field = set.GetType().GetField("NotApplicable", BindingFlags.Public | BindingFlags.Static);
    if (field?.GetValue(null) is IEnumerable dict)
    {
        foreach (var item in dict)
        {
            var key = item.GetType().GetProperty("Key")!.GetValue(item)!.ToString()!;
            var value = (DcaRules.NotApplicableRule)item.GetType().GetProperty("Value")!.GetValue(item)!;
            yield return (key, value.Title, value.Reason);
        }
    }
}

sealed record Entry(string Set, string Id, string Title, string Rationale, string Selects, string Checks, string Status, string? Reason, string? Maturity, bool Freezable);
