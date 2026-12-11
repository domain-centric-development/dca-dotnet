using System.Collections.Generic;
using System.Linq;
using DomainCentric.ArchRules.Rules;
using Xunit;

namespace DomainCentric.ArchRules.Tests.Rules;

/// <summary>Self-test of <see cref="HexagonalRules"/> — the Hexagonal, Layered and Onion sets share one fixture tree.</summary>
public sealed class HexagonalRulesTests
{
    private const string Good = "DomainCentric.ArchRules.Tests.Fixtures.Hexagonal.Good";
    private const string Bad = "DomainCentric.ArchRules.Tests.Fixtures.Hexagonal.Bad";

    private static readonly IReadOnlyDictionary<string, string> NoNegativeFixture = new Dictionary<string, string>
    {
        ["DCA-HEX-016"] = "informational diagnostic, never fails - EnumMemberNamesAreObservedOnTheBadFixtureOnly shows it",
        ["DCA-HEX-017"] = "its roles are empty in every preset - ListenersThatDriveAnInputPort* configure them on the Listeners fixture",
        ["DCA-HEX-018"] = "negative fixture in ControllerPlace - AControllerOutsideTheIncomingAdaptersIsReported",
        ["DCA-HEX-019"] = "negative fixture in PortPlace - AnOutputPortImplementedOutsideTheOutgoingAdaptersIsReported",
        ["DCA-HEX-020"] = "informational diagnostic, never fails - a role read in the adapter's code is observed in Authorization.Bad",
        ["DCA-HEX-022"] = "negative fixture in GodPort - AnOutputPortServingUnrelatedConceptsIsReported",
        ["DCA-HEX-023"] = "negative fixture in Medium - AnOutputPortCarryingTheMediumIsReported",

    };

    private static readonly string[] ExpectedIds = { "DCA-HEX-001", "DCA-HEX-002", "DCA-HEX-003", "DCA-HEX-004", "DCA-HEX-005", "DCA-HEX-006", "DCA-HEX-007", "DCA-HEX-008", "DCA-HEX-009", "DCA-HEX-010", "DCA-HEX-011", "DCA-HEX-012", "DCA-HEX-013", "DCA-HEX-014", "DCA-HEX-016", "DCA-HEX-017", "DCA-HEX-018", "DCA-HEX-019", "DCA-HEX-020", "DCA-HEX-021", "DCA-HEX-022", "DCA-HEX-023" };

    private static DcaArchitecture Arch(string ns) =>
        DcaArchitecture.Load(DcaLayout.ForRootNamespace(ns), typeof(HexagonalRulesTests).Assembly);

    private static HexagonalRules Rules(string ns) => new HexagonalRules(DcaLayout.ForRootNamespace(ns));

    public static IEnumerable<object[]> RuleIds() => ExpectedIds.Select(id => new object[] { id });

    public static IEnumerable<object[]> NegativeRuleIds() =>
        ExpectedIds.Where(id => !NoNegativeFixture.ContainsKey(id)).Select(id => new object[] { id });

    [Fact]
    public void RuleSetHasStableShape()
    {
        var set = Rules(Good);
        Assert.Equal("hexagonal", set.Name);
        Assert.Equal(ExpectedIds, set.Rules.Select(r => r.Id).ToArray());
        Assert.All(HexagonalRules.NotApplicable.Keys, id => Assert.DoesNotContain(id, ExpectedIds));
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

    /// <summary>
    /// DCA-HEX-021: a void method (through an async state machine), a property setter and a value-returning method
    /// that writes a field are reported; a query and a getter are not, nor the repository that stores the aggregate.
    /// </summary>
    [Fact]
    public void AnOutgoingAdapterThatChangesAnAggregateIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-021").Check(Arch(Bad))).Message;

        Assert.Contains("OrderArchive.ArchiveAsync calls Order.Cancel - it returns no value", message, System.StringComparison.Ordinal);
        Assert.Contains("OrderArchive.Annotate calls Order.set_Note - a property setter", message, System.StringComparison.Ordinal);
        Assert.Contains("OrderArchive.Remind calls Order.Remind - it writes the field _reminders", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("IsLargerThan", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("get_", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("InMemoryOrderRepository", message, System.StringComparison.Ordinal);
    }

    private static DcaLayout ListenerLayout(string ns) => DcaLayout.ForRootNamespace(ns).WithFrameworkTypes(
        FrameworkTypes.AspNetCore() with
        {
            EventListenerTypes = new[] { ns + ".Infrastructure.Events.IEventListener" },
            TransactionalEventListenerTypes = new[] { ns + ".Infrastructure.Events.ITransactionalEventListener" },
        });

    private static void CheckListeners(string ns)
    {
        var layout = ListenerLayout(ns);
        new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-017")
            .Check(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly));
    }

    [Fact]
    public void ASynchronousListenerThatDrivesAnInputPortIsReported()
    {
        const string ns = "DomainCentric.ArchRules.Tests.Fixtures.Listeners.Bad";
        var message = Assert.Throws<DcaRuleViolationException>(() => CheckListeners(ns)).Message;

        Assert.Contains("Listeners.Bad.Ledger.Adapter.Incoming.Event.PostingNotifier drives IUseCase.ExecuteAsync inside the transaction that raised the event", message);
    }

    [Fact]
    public void ATransactionalListenerAndASynchronousTranslatorPass() =>
        CheckListeners("DomainCentric.ArchRules.Tests.Fixtures.Listeners.Good");

    [Fact]
    public void TheListenerRolesAreEmptyInEveryPreset()
    {
        Assert.Empty(FrameworkTypes.AspNetCore().EventListenerTypes);
        Assert.Empty(FrameworkTypes.AspNetCore().TransactionalEventListenerTypes);
        Assert.Empty(FrameworkTypes.None().TransactionalEventListenerTypes);
    }

    private static void CheckControllerPlace(string ns)
    {
        var layout = DcaLayout.ForRootNamespace(ns);
        new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-018")
            .Check(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly));
    }

    [Fact]
    public void AControllerOutsideTheIncomingAdaptersIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => CheckControllerPlace("DomainCentric.ArchRules.Tests.Fixtures.ControllerPlace.Bad")).Message;

        Assert.Contains("Application.Shared.LedgerController is a controller outside the incoming adapters", message);
        Assert.Contains("Infrastructure.LedgerResource is a controller outside the incoming adapters", message);
    }

    private static void CheckGodPort(string ns)
    {
        var layout = DcaLayout.ForRootNamespace(ns);
        new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-022")
            .Check(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly));
    }

    /// <summary>
    /// DCA-HEX-022: the port whose methods fall into two groups sharing no domain type is reported, with each group's
    /// methods and the types that hold it; the method naming no domain type is in no group.
    /// </summary>
    [Fact]
    public void AnOutputPortServingUnrelatedConceptsIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => CheckGodPort("DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad")).Message;

        Assert.Contains("ICustomerPricing has 2 method groups", message, System.StringComparison.Ordinal);
        Assert.Contains("{FindCustomerAsync(CustomerId), SaveCustomerAsync(Customer)} held by Customer, CustomerId", message, System.StringComparison.Ordinal);
        Assert.Contains("{PriceOf(String)} held by Price", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("Count", message, System.StringComparison.Ordinal);
    }

    /// <summary>
    /// A repository whose methods all name its aggregate, a port with a property naming no domain type, overloads of
    /// one lookup and a one-method port all pass.
    /// </summary>
    [Fact]
    public void OneConceptAnUntypedMemberOverloadsAndAOneMethodPortPass() =>
        CheckGodPort("DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good");

    private static void CheckMedium(string ns)
    {
        var layout = DcaLayout.ForRootNamespace(ns);
        new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-023")
            .Check(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly));
    }

    /// <summary>
    /// DCA-HEX-023: a file list in a task, a directory, a stream parameter, an I/O failure wrapped in the return type, a
    /// reader bound through an inherited generic method, a writer array and a socket are reported; a method of the same
    /// port naming none is not.
    /// </summary>
    [Fact]
    public void AnOutputPortCarryingTheMediumIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => CheckMedium("DomainCentric.ArchRules.Tests.Fixtures.Medium.Bad")).Message;

        Assert.Contains("ILoanFiles.LoanFilesAsync() carries System.IO.FileInfo", message, System.StringComparison.Ordinal);
        Assert.Contains("ILoanFiles.Archive(LoanId) carries System.IO.DirectoryInfo", message, System.StringComparison.Ordinal);
        Assert.Contains("ILoanFiles.WriteAsync(LoanId, Stream) carries System.IO.Stream", message, System.StringComparison.Ordinal);
        Assert.Contains("ILoanFiles.LastFailureAsync() carries System.IO.IOException", message, System.StringComparison.Ordinal);
        Assert.Contains("IMemberText.Open() carries System.IO.StreamReader", message, System.StringComparison.Ordinal);
        Assert.Contains("IMemberText.Flush(TextWriter[]) carries System.IO.TextWriter", message, System.StringComparison.Ordinal);
        Assert.Contains("IMemberText.Connection() carries System.Net.Sockets.Socket", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("Count()", message, System.StringComparison.Ordinal);
        Assert.DoesNotContain("ISource.Open", message, System.StringComparison.Ordinal);
    }

    /// <summary>A repository speaking the model with an adapter that reads files, and a port inheriting the platform's Dispose, pass.</summary>
    [Fact]
    public void AnOutputPortSpeakingTheModelPasses() =>
        CheckMedium("DomainCentric.ArchRules.Tests.Fixtures.Medium.Good");

    private static void CheckPortPlace(string ns)
    {
        var layout = DcaLayout.ForRootNamespace(ns);
        new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-019")
            .Check(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly));
    }

    [Fact]
    public void AnOutputPortImplementedOutsideTheOutgoingAdaptersIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => CheckPortPlace("DomainCentric.ArchRules.Tests.Fixtures.PortPlace.Bad")).Message;

        Assert.Contains("Infrastructure.SmtpMailer implements an output port but is placed in the infrastructure layer", message);
        Assert.Contains("Application.Shared.ConsoleMailer implements an output port but is placed in the application layer", message);
    }

    /// <summary>An implementation in an outgoing adapter passes, and so does the bridge to a second use case.</summary>
    [Fact]
    public void AnOutputPortImplementedInAnOutgoingAdapterOrBridgedToAUseCasePasses() =>
        CheckPortPlace("DomainCentric.ArchRules.Tests.Fixtures.PortPlace.Good");

    [Fact]
    public void ControllersInTheIncomingAdaptersPass() =>
        CheckControllerPlace("DomainCentric.ArchRules.Tests.Fixtures.ControllerPlace.Good");

    [Fact]
    public void DomainServiceRuleNamesInjectedAndStaticUse()
    {
        var ex = Assert.Throws<DcaRuleViolationException>(() => Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-012").Check(Arch(Bad)));
        Assert.Contains("OrderController depends on the domain service", ex.Message);
        Assert.Contains("OrderQuoteController depends on the domain service", ex.Message);
    }

    [Fact]
    public void InputPortRuleNamesTheOutgoingAdapter()
    {
        var ex = Assert.Throws<DcaRuleViolationException>(() => Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-013").Check(Arch(Bad)));
        Assert.Contains("ReorderingAdapter depends on the input port", ex.Message);
    }

    private const string Infra = "DomainCentric.ArchRules.Tests.Fixtures.Layout.Infra";

    /// <summary>A module's own Infrastructure namespace counts; the shared kernel's is shared support.</summary>
    [Fact]
    public void OutgoingAdapterMayReuseOwnAndGlobalInfrastructure()
    {
        var rule = new HexagonalRules(DcaLayout.ForRootNamespace(Infra)).Rules.Single(r => r.Id == "DCA-HEX-005");
        var arch = DcaArchitecture.Load(DcaLayout.ForRootNamespace(Infra), typeof(HexagonalRulesTests).Assembly);
        rule.Check(arch);
    }

    [Fact]
    public void GetHandlersThatDriveACommandAreReportedByAttributeAndByName()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-014").Check(Arch(Bad))).Message;

        Assert.Contains("OrderLinkResource.Reorder handles GET and drives IUseCase.ExecuteAsync with the command PlaceOrderCommand", message);
        Assert.Contains("ReorderPage.OnGetAsync handles GET", message);
    }

    [Fact]
    public void AGeneralVerbAttributeRestrictedToGetIsSelected()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-014").Check(Arch(Bad))).Message;

        Assert.Contains("OrderLinkResource.Repeat handles GET and drives", message);
    }

    [Fact]
    public void TheGetMappingRoleTakesAnAttributeEntry()
    {
        Assert.Contains("Microsoft.AspNetCore.Mvc.AcceptVerbsAttribute#HttpMethods=GET", FrameworkTypes.AspNetCore().GetMappingAttributeTypes);
        Assert.Throws<System.ArgumentException>(() => FrameworkTypes.None() with { GetMappingAttributeTypes = new[] { "X.MappingAttribute#HttpMethods" } });
    }

    [Fact]
    public void AnActionThatNamesNoHttpMethodIsAGetHandler()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-014").Check(Arch(Bad))).Message;

        Assert.Contains("OrderLinkResource.Again handles GET and drives", message);
        Assert.Contains("OrderLinkResource.Renew handles GET and drives", message);
        Assert.DoesNotContain("ReorderPage.Preview", message);
    }

    [Fact]
    public void TheGetMappingRoleTakesAnActionThatNamesNoHttpMethod()
    {
        Assert.Contains("Microsoft.AspNetCore.Mvc.Routing.IActionHttpMethodProvider#HttpMethods=", FrameworkTypes.AspNetCore().GetMappingAttributeTypes);
        Assert.Contains("Microsoft.AspNetCore.Mvc.NonActionAttribute", FrameworkTypes.AspNetCore().NonActionAttributeTypes);
        Assert.Empty(FrameworkTypes.None().NonActionAttributeTypes);
    }

    [Fact]
    public void WithoutGetRolesNoHandlerIsSelected()
    {
        var layout = DcaLayout.ForRootNamespace(Bad).WithFrameworkTypes(FrameworkTypes.AspNetCore() with
        {
            GetMappingAttributeTypes = System.Array.Empty<string>(),
            GetHandlerNamePrefixes = System.Array.Empty<string>(),
        });

        new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-014").Check(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly));
    }

    [Fact]
    public void EnumMemberNamesAreObservedOnTheBadFixtureOnly()
    {
        Assert.Empty(Rules(Good).Rules.Single(r => r.Id == "DCA-HEX-016").Observe(Arch(Good)));

        var observed = string.Join("\n", Rules(Bad).Rules.Single(r => r.Id == "DCA-HEX-016").Observe(Arch(Bad)));
        Assert.Contains("OrderStatusText.Plain calls ToString on the enum", observed);
        Assert.Contains("OrderStatusText.Formatted calls ToString on the enum", observed);
        Assert.Contains("OrderStatusText.Interpolated interpolates the enum", observed);
        // The compiler turns concatenation into a constrained ToString; composite formatting boxes the value.
        Assert.Contains("OrderStatusText.Concatenated calls ToString on the enum", observed);
        Assert.Contains("OrderStatusText.Composite formats into text (String.Format) the enum", observed);
        Assert.Contains("OrderStatusText.Named calls Enum.GetName on the enum", observed);
    }

    private const string AuthorizationBad = "DomainCentric.ArchRules.Tests.Fixtures.Authorization.Bad";
    private const string AuthorizationGood = "DomainCentric.ArchRules.Tests.Fixtures.Authorization.Good";

    [Fact]
    public void ARoleReadInTheAdaptersCodeIsObserved()
    {
        var observed = Rules(AuthorizationBad).Rules.Single(r => r.Id == "DCA-HEX-020").Observe(Arch(AuthorizationBad));

        var line = Assert.Single(observed);
        Assert.Contains("LedgerController.CloseBooks reads the caller's roles through ICaller.IsInRole()", line);
        Assert.Contains("[Authorize]", line);
    }

    [Fact]
    public void ACheckDeclaredWithTheAuthorizationAttributeIsNotObserved() =>
        Assert.Empty(Rules(AuthorizationGood).Rules.Single(r => r.Id == "DCA-HEX-020").Observe(Arch(AuthorizationGood)));

    [Fact]
    public void WithoutAnAuthorizationAttributeNothingIsSelected()
    {
        var layout = DcaLayout.ForRootNamespace(AuthorizationBad).WithFrameworkTypes(FrameworkTypes.None());

        Assert.Empty(new HexagonalRules(layout).Rules.Single(r => r.Id == "DCA-HEX-020").Observe(DcaArchitecture.Load(layout, typeof(HexagonalRulesTests).Assembly)));
    }
}
