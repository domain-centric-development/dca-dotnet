using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace DomainCentric.ArchRules.Tests.Core;

/// <summary>The SARIF file of a run: every catalog rule with its state, one result per violation, located in source.</summary>
public sealed class SarifTests
{
    private const string Good = "DomainCentric.ArchRules.Tests.Fixtures.Naming.Good";
    private const string Bad = "DomainCentric.ArchRules.Tests.Fixtures.Naming.Bad";
    private const string RuleId = "DCA-NAM-001";

    private static readonly string ProjectRoot = DcaSarif.StartDirectory(AppContext.BaseDirectory);

    private static JsonElement Run(string ns, DcaRuleSelection selection)
    {
        var architecture = DcaArchitecture.Load(DcaLayout.ForRootNamespace(ns), typeof(SarifTests).Assembly);
        var rules = DcaRules.SelectFlat(architecture.Layout, selection);
        var outcomes = rules.Where(r => r.Id == RuleId).Select(r => DcaRuleExecution.Execute(r, architecture, selection)).ToList();
        var text = DcaSarif.Render(new DcaSarifRun(selection, rules, outcomes, new[] { typeof(SarifTests).Assembly }, ProjectRoot));
        return JsonDocument.Parse(text).RootElement;
    }

    private static JsonElement Descriptor(JsonElement sarif, string id) =>
        sarif.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("rules").EnumerateArray()
            .Single(r => r.GetProperty("id").GetString() == id);

    [Fact]
    public void AViolationIsOneResultWithItsRuleAndSourceFile()
    {
        var sarif = Run(Bad, DcaRuleSelection.All());
        var run = sarif.GetProperty("runs")[0];
        var results = run.GetProperty("results").EnumerateArray().ToList();

        Assert.NotEmpty(results);
        var result = results[0];
        Assert.Equal(RuleId, result.GetProperty("ruleId").GetString());
        Assert.Equal("error", result.GetProperty("level").GetString());
        Assert.DoesNotContain("[DCA-", result.GetProperty("message").GetProperty("text").GetString(), StringComparison.Ordinal);
        var index = result.GetProperty("ruleIndex").GetInt32();
        Assert.Equal(RuleId, run.GetProperty("tool").GetProperty("driver").GetProperty("rules")[index].GetProperty("id").GetString());
        var artifact = result.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation");
        Assert.Equal("PROJECTROOT", artifact.GetProperty("uriBaseId").GetString());
        var uri = artifact.GetProperty("uri").GetString()!;
        Assert.StartsWith("Fixtures/Naming/Bad/", uri, StringComparison.Ordinal);
        Assert.EndsWith(".cs", uri, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(ProjectRoot, uri)));
        Assert.StartsWith("file:///", run.GetProperty("originalUriBaseIds").GetProperty("PROJECTROOT").GetProperty("uri").GetString(), StringComparison.Ordinal);
        Assert.True(run.GetProperty("invocations")[0].GetProperty("executionSuccessful").GetBoolean());
    }

    [Fact]
    public void AMethodIsLocatedByFileAndLine()
    {
        var locator = DcaSourceLocator.For(new[] { typeof(SarifTests).Assembly });

        var location = locator.Find($"Method System.Void {typeof(SarifTests).FullName}::AMethodIsLocatedByFileAndLine() is slow");

        Assert.NotNull(location);
        Assert.EndsWith("SarifTests.cs", location!.File, StringComparison.Ordinal);
        Assert.True(location.Line > 1);
    }

    [Fact]
    public void ADisabledAndAnExperimentalRuleAreListedWithTheirState()
    {
        var sarif = Run(Bad, DcaRuleSelection.All().Excluding("DCA-NAM-003", "no wiring convention").Warning(RuleId, "migrating"));

        var off = Descriptor(sarif, "DCA-NAM-003");
        Assert.Equal("disabled", off.GetProperty("properties").GetProperty("state").GetString());
        Assert.Equal("no wiring convention", off.GetProperty("properties").GetProperty("reason").GetString());
        var experimental = Descriptor(sarif, "DCA-TAC-035");
        Assert.Equal("experimental-off", experimental.GetProperty("properties").GetProperty("state").GetString());
        Assert.Equal("experimental", experimental.GetProperty("properties").GetProperty("maturity").GetString());
        Assert.False(experimental.GetProperty("defaultConfiguration").GetProperty("enabled").GetBoolean());
        Assert.Equal("enabled", Descriptor(sarif, RuleId).GetProperty("properties").GetProperty("state").GetString());

        var overrides = sarif.GetProperty("runs")[0].GetProperty("invocations")[0].GetProperty("ruleConfigurationOverrides").EnumerateArray().ToList();
        Assert.Contains(overrides, o => o.GetProperty("descriptor").GetProperty("id").GetString() == "DCA-NAM-003"
            && !o.GetProperty("configuration").GetProperty("enabled").GetBoolean());
        Assert.Contains(overrides, o => o.GetProperty("descriptor").GetProperty("id").GetString() == RuleId
            && o.GetProperty("configuration").GetProperty("level").GetString() == "warning");
        Assert.All(sarif.GetProperty("runs")[0].GetProperty("results").EnumerateArray(), r => Assert.Equal("warning", r.GetProperty("level").GetString()));
    }

    [Fact]
    public void AGreenRunListsEveryCatalogRuleInRulesJsonOrderAndNoResult()
    {
        var sarif = Run(Good, DcaRuleSelection.All());

        Assert.Equal("2.1.0", sarif.GetProperty("version").GetString());
        Assert.Empty(sarif.GetProperty("runs")[0].GetProperty("results").EnumerateArray());
        var driver = sarif.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver");
        Assert.Equal(DcaSarif.ToolName, driver.GetProperty("name").GetString());
        var ids = driver.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToList();
        var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectRoot, "../../rules.json"))).RootElement;
        Assert.Equal(catalog.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString()), ids);
        Assert.Equal(catalog.GetProperty("version").GetString(), driver.GetProperty("version").GetString());
        foreach (var rule in driver.GetProperty("rules").EnumerateArray())
        {
            Assert.True(rule.GetProperty("shortDescription").TryGetProperty("text", out _));
            Assert.True(rule.GetProperty("properties").TryGetProperty("state", out _));
        }
    }

    [Fact]
    public void TheWriterReplacesTheFileAndTheEnvironmentDecidesWhere()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dca-sarif-" + Guid.NewGuid().ToString("N"));
        var none = new Dictionary<string, string>();
        try
        {
            Assert.Equal(Path.Combine(directory, "TestResults", "dca", "rules.sarif"), DcaSarif.TargetFile(directory, none, _ => null));
            Assert.Null(DcaSarif.TargetFile(directory, none, v => v == DcaSarif.PathVariable ? "off" : null));
            Assert.Null(DcaSarif.TargetFile(directory, new Dictionary<string, string> { [DcaSarif.EnabledKey] = "false" }, _ => null));
            var file = DcaSarif.TargetFile(directory, new Dictionary<string, string> { [DcaSarif.PathKey] = "out/x.sarif" }, v => v == DcaSarif.PathVariable ? "env.sarif" : null)!;
            Assert.Equal(Path.Combine(directory, "env.sarif"), file);
            Assert.Equal(directory, DcaSarif.ProjectRoot(directory, none, v => v == DcaSarif.RootVariable ? directory : null));

            DcaSarif.Write(Path.Combine(directory, "a", "b.sarif"), new DcaSarifRun(DcaRuleSelection.All(), Array.Empty<IDcaRule>(), Array.Empty<DcaRuleOutcome>(), Array.Empty<System.Reflection.Assembly>(), directory));
            Assert.True(File.Exists(Path.Combine(directory, "a", "b.sarif")));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
