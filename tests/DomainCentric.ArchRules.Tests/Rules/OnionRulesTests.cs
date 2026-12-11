using System.Collections.Generic;
using System.Linq;
using DomainCentric.ArchRules.Rules;
using Xunit;

namespace DomainCentric.ArchRules.Tests.Rules;

/// <summary>Self-test of <see cref="OnionRules"/> — the Hexagonal, Layered and Onion sets share one fixture tree.</summary>
public sealed class OnionRulesTests
{
    private const string Good = "DomainCentric.ArchRules.Tests.Fixtures.Hexagonal.Good";
    private const string Bad = "DomainCentric.ArchRules.Tests.Fixtures.Hexagonal.Bad";

    private static readonly IReadOnlyDictionary<string, string> NoNegativeFixture = new Dictionary<string, string>
    {
        ["DCA-ONI-004"] = "negative fixture in Fixtures.Asynchrony, see below",
        ["DCA-ONI-005"] = "negative fixture in Fixtures.Outside, see below",
        ["DCA-ONI-006"] = "negative fixture in Fixtures.LineSplit, see below",
    };

    private const string Asynchrony = "DomainCentric.ArchRules.Tests.Fixtures.Asynchrony";
    private const string Outside = "DomainCentric.ArchRules.Tests.Fixtures.Outside";
    private const string LineSplit = "DomainCentric.ArchRules.Tests.Fixtures.LineSplit";

    private static readonly string[] ExpectedIds = { "DCA-ONI-001", "DCA-ONI-002", "DCA-ONI-003", "DCA-ONI-004", "DCA-ONI-005", "DCA-ONI-006" };

    private static DcaArchitecture Arch(string ns) =>
        DcaArchitecture.Load(DcaLayout.ForRootNamespace(ns), typeof(OnionRulesTests).Assembly);

    private static OnionRules Rules(string ns) => new OnionRules(DcaLayout.ForRootNamespace(ns));

    /// <summary>
    /// Experimental and stricter than the shared good fixture, whose aggregate reads the system clock; the positive
    /// fixture is in Fixtures.Outside, see below.
    /// </summary>
    private static readonly string[] NotOnTheSharedGoodFixture = { "DCA-ONI-005" };

    public static IEnumerable<object[]> RuleIds() =>
        ExpectedIds.Where(id => !NotOnTheSharedGoodFixture.Contains(id)).Select(id => new object[] { id });

    public static IEnumerable<object[]> NegativeRuleIds() =>
        ExpectedIds.Where(id => !NoNegativeFixture.ContainsKey(id)).Select(id => new object[] { id });

    [Fact]
    public void RuleSetHasStableShape()
    {
        var set = Rules(Good);
        Assert.Equal("onion", set.Name);
        Assert.Equal(ExpectedIds, set.Rules.Select(r => r.Id).ToArray());
        Assert.All(OnionRules.NotApplicable.Keys, id => Assert.DoesNotContain(id, ExpectedIds));
        Assert.All(set.Rules, r => Assert.False(string.IsNullOrWhiteSpace(r.Title)));
        Assert.All(set.Rules, r => Assert.False(string.IsNullOrWhiteSpace(r.Rationale)));
    }

    [Theory]
    [MemberData(nameof(RuleIds))]
    public void GoodFixturePasses(string id)
    {
        var rule = Rules(Good).Rules.Single(r => r.Id == id);
        rule.Check(Arch(Good));
    }

    [Theory]
    [MemberData(nameof(NegativeRuleIds))]
    public void BadFixtureFails(string id)
    {
        var rule = Rules(Bad).Rules.Single(r => r.Id == id);
        var ex = Assert.Throws<DcaRuleViolationException>(() => rule.Check(Arch(Bad)));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void ASynchronousDomainPasses() =>
        Check(DcaLayout.ForRootNamespace(Asynchrony + ".Good"));

    /// <summary>A task and a cancellation token in the domain, not the application layer and not an awaitable of the code base's own.</summary>
    [Fact]
    public void AsynchronousTypesInTheDomainAreReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Check(DcaLayout.ForRootNamespace(Asynchrony + ".Bad"))).Message;

        Assert.Contains("Domain.Ledger depends on System.Threading.Tasks.Task, System.Threading.Tasks.Task`1", message, System.StringComparison.Ordinal);
        Assert.Contains("Domain.PostingFeed depends on System.Threading.CancellationToken", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("RecordPostingUseCase", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("Domain.Posting depends", message, System.StringComparison.Ordinal);
    }

    [Fact]
    public void TheAsynchronousTypesAreConfigurable()
    {
        var ns = Asynchrony + ".Bad";
        var own = DcaLayout.ForRootNamespace(ns).WithAsynchronousTypes(ns + ".Ledger.Domain.Deferred");

        var message = Assert.Throws<DcaRuleViolationException>(() => Check(own)).Message;

        Assert.Contains("Domain.Posting depends", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("Domain.Ledger depends", message, System.StringComparison.Ordinal);
        Check(DcaLayout.ForRootNamespace(ns).WithAsynchronousTypes());
    }

    /// <summary>DCA-ONI-005: a domain handed its instant and its clock, a URI, in-memory readers; a use case reading the clock.</summary>
    [Fact]
    public void ADomainThatReachesNothingOutsidePasses() => CheckRule(Outside + ".Good", "DCA-ONI-005");

    /// <summary>DCA-ONI-005: files, the environment, the system clock (once in a lambda), processes, the network and the console, the shared kernel's included.</summary>
    [Fact]
    public void ADomainReachingOutsideIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => CheckRule(Outside + ".Bad", "DCA-ONI-005")).Message;

        Assert.Contains("Domain.Statement depends on System.IO.File, System.IO.FileNotFoundException", message, System.StringComparison.Ordinal);
        Assert.Contains("System.Diagnostics.Process", message, System.StringComparison.Ordinal);
        Assert.Contains("System.Console", message, System.StringComparison.Ordinal);
        Assert.Contains("System.Net.Dns", message, System.StringComparison.Ordinal);
        Assert.Contains("Domain.Ledger depends on System.Diagnostics.Stopwatch, System.Environment", message, System.StringComparison.Ordinal);
        Assert.Contains("Domain.Ledger reads the system clock through System.DateTime.Now, System.DateTime.UtcNow", message, System.StringComparison.Ordinal);
        Assert.Contains("SharedKernel.Domain.Period reads the system clock through System.DateTimeOffset.UtcNow", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("System.Uri", message, System.StringComparison.Ordinal);
    }

    /// <summary>DCA-ONI-006: a value object splitting its own notation, a use case reading lines.</summary>
    [Fact]
    public void ADomainThatSplitsNoLinesPasses() => CheckRule(LineSplit + ".Good", "DCA-ONI-006");

    /// <summary>DCA-ONI-006: ReadLine on a reader (once in a lambda), File.ReadAllLines, EnumerateLines and Console.ReadLine; Split is not seen.</summary>
    [Fact]
    public void ADomainSplittingLinesIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => CheckRule(LineSplit + ".Bad", "DCA-ONI-006")).Message;

        Assert.Contains("Domain.Journal splits text into lines through System.Console.ReadLine, System.IO.File.ReadAllLines,"
            + " System.IO.TextReader.ReadLine, System.IO.TextReader.ReadLineAsync, System.MemoryExtensions.EnumerateLines", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("String.Split", message, System.StringComparison.Ordinal);
    }

    private static void CheckRule(string ns, string id)
    {
        var layout = DcaLayout.ForRootNamespace(ns);
        new OnionRules(layout).Rules.Single(r => r.Id == id).Check(DcaArchitecture.Load(layout, typeof(OnionRulesTests).Assembly));
    }

    private static void Check(DcaLayout layout) =>
        new OnionRules(layout).Rules.Single(r => r.Id == "DCA-ONI-004")
            .Check(DcaArchitecture.Load(layout, typeof(OnionRulesTests).Assembly));
}

