using System;
using System.Collections.Generic;
using System.Linq;
using DomainCentric.ArchRules.Rules;
using Xunit;

namespace DomainCentric.ArchRules.Tests.Rules;

public sealed class TacticalPatternRulesTests
{
    private const string Good = "DomainCentric.ArchRules.Tests.Fixtures.Tactical.Good";
    private const string Bad = "DomainCentric.ArchRules.Tests.Fixtures.Tactical.Bad";
    private const string Statics = "DomainCentric.ArchRules.Tests.Fixtures.Tactical.Statics";

    private static readonly IReadOnlyDictionary<string, string> NoNegativeFixture = new Dictionary<string, string>
    {
        ["DCA-TAC-025"] = "negative fixture in Primitives - BarePrimitivesInTheDomainAreReported",
        ["DCA-TAC-026"] = "negative fixture in Ownership - AnOwnedAggregateWithoutAScopedLookupIsReported",
        ["DCA-TAC-027"] = "negative fixture in Gateways - AModelTypeThatHoldsOrObtainsADomainGatewayIsReported",
        ["DCA-TAC-028"] = "negative fixture in ModelCut - ARootWithoutAPackageOfItsOwnIsReported",
        ["DCA-TAC-029"] = "negative fixture in ModelCut - AnEntityOutsideItsAggregatePackageIsReported",
        ["DCA-TAC-030"] = "negative fixture in ModelCut - AnAggregatePackageUsingAnotherIsReported",
        ["DCA-TAC-031"] = "negative fixture in ModelCut - TheModelPackageReachingDownIsReported",
        ["DCA-TAC-032"] = "negative fixture in ModelPlacement - AnEventAwayFromItsRaisingAggregateIsReported",
        ["DCA-TAC-033"] = "negative fixture in ModelPlacement - ASpecificationAwayFromItsAggregateIsReported",
        ["DCA-TAC-034"] = "negative fixture in ModelPlacement - AFactoryAwayFromItsAggregateIsReported",
        ["DCA-TAC-035"] = "negative fixture in RootPorts - ARootCarriedBySeveralPortsIsReported",
    };

    /// <summary>Experimental and stricter than the shared good fixture; its positive fixture is Primitives.Good.</summary>
    private static readonly string[] NotOnTheSharedGoodFixture = { "DCA-TAC-025", "DCA-TAC-026", "DCA-TAC-028", "DCA-TAC-029", "DCA-TAC-030", "DCA-TAC-031", "DCA-TAC-032", "DCA-TAC-033", "DCA-TAC-034", "DCA-TAC-035" };

    private static readonly string[] ExpectedIds = Enumerable.Range(1, 21).Select(i => $"DCA-TAC-{i:000}").Append("DCA-TAC-023").Append("DCA-TAC-024").Append("DCA-TAC-025").Append("DCA-TAC-026").Append("DCA-TAC-027").Append("DCA-TAC-028").Append("DCA-TAC-029").Append("DCA-TAC-030").Append("DCA-TAC-031").Append("DCA-TAC-032").Append("DCA-TAC-033").Append("DCA-TAC-034").Append("DCA-TAC-035").ToArray();

    public static IEnumerable<object[]> RuleIds() =>
        ExpectedIds.Where(id => !NotOnTheSharedGoodFixture.Contains(id)).Select(id => new object[] { id });

    public static IEnumerable<object[]> NegativeRuleIds() =>
        ExpectedIds.Where(id => !NoNegativeFixture.ContainsKey(id)).Select(id => new object[] { id });

    private static DcaArchitecture Arch(string ns) =>
        DcaArchitecture.Load(DcaLayout.ForRootNamespace(ns), typeof(TacticalPatternRulesTests).Assembly);

    private static IDcaRule Rule(string ns, string id) =>
        new TacticalPatternRules(DcaLayout.ForRootNamespace(ns)).Rules.Single(r => r.Id == id);

    [Fact]
    public void RuleSetHasStableShape()
    {
        var set = new TacticalPatternRules(DcaLayout.ForRootNamespace(Good));
        Assert.Equal("tactical", set.Name);
        Assert.Equal(ExpectedIds, set.Rules.Select(r => r.Id).ToArray());
        Assert.Empty(TacticalPatternRules.NotApplicable.Keys.Intersect(set.Rules.Select(r => r.Id)));
        Assert.All(set.Rules, r => Assert.False(string.IsNullOrWhiteSpace(r.Title) || string.IsNullOrWhiteSpace(r.Rationale)));
    }

    [Theory]
    [MemberData(nameof(RuleIds))]
    public void GoodFixturePasses(string id) => Rule(Good, id).Check(Arch(Good));

    [Theory]
    [MemberData(nameof(NegativeRuleIds))]
    public void BadFixtureFails(string id)
    {
        var ex = Assert.Throws<DcaRuleViolationException>(() => Rule(Bad, id).Check(Arch(Bad)));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    /// <summary>
    /// A static port breaks persistence ignorance (TAC-002); a static member is not instance state, so
    /// TAC-003, TAC-007 and TAC-008 all pass over one. The three read the same thing, in both languages.
    /// </summary>
    [Fact]
    public void StaticMembersArePortsButNotAggregateOrEntityState()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(Statics, "DCA-TAC-002").Check(Arch(Statics))).Message;
        Assert.Contains("Lookup", message, System.StringComparison.Ordinal);
        foreach (var id in new[] { "DCA-TAC-003", "DCA-TAC-007", "DCA-TAC-008" })
        {
            Rule(Statics, id).Check(Arch(Statics));
        }
    }

    [Theory]
    [InlineData("DCA-TAC-003", "Order", "LinkedOrder")]
    [InlineData("DCA-TAC-003", "Order", "SuppliedOrder")]
    [InlineData("DCA-TAC-007", "Shipment", "LinkedOrder")]
    [InlineData("DCA-TAC-008", "ReferenceValue", "Order")]
    public void MarkerInterfacesAndWrappersCannotHideIdentities(string id, string owner, string member)
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(Bad, id).Check(Arch(Bad))).Message;
        Assert.Contains(owner + " has field '" + member + "'", message);
    }

    /// <summary>
    /// A container of the aggregate's own type holds <em>other</em> instances of that aggregate. Direct references and containers are both rejected.
    /// </summary>
    [Fact]
    public void ContainersOfTheOwnAggregateTypeAreReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(Bad, "DCA-TAC-003").Check(Arch(Bad))).Message;
        foreach (var container in new[] { "Children", "Siblings", "ByName", "Tree" })
        {
            Assert.Matches($"Category has field '{container}' containing .*Category", message);
        }

        Assert.Contains("'Root'", message);
        Assert.Matches("Order has field 'Customer' of type .*Customer", message);
    }

    /// <summary>
    /// The aggregate comes from the bound type argument, and the name must name it. A repository
    /// bound to one aggregate and named after another is what name-only resolution could not see;
    /// a generic intermediate port binds a type variable and is skipped instead of misreported.
    /// </summary>
    [Fact]
    public void PublicConstructorsOfAggregateRootsAreReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(Bad, "DCA-TAC-023").Check(Arch(Bad))).Message;
        Assert.Contains("Tactical.Bad.Ordering.Domain.Model.Order declares public constructor", message, StringComparison.Ordinal);
        Assert.Contains("Reconstitute", message, StringComparison.Ordinal);
    }

    [Fact]
    public void RepositoriesAreNamedAfterTheAggregateTheyBind()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(Bad, "DCA-TAC-016").Check(Arch(Bad))).Message;
        Assert.Contains("IShipmentRepository binds", message, StringComparison.Ordinal);
        Assert.Contains("name it OrderRepository", message, StringComparison.Ordinal);
        Assert.DoesNotContain("IAuditedRepository", message, StringComparison.Ordinal);

        Rule(Good, "DCA-TAC-016").Check(Arch(Good));
    }

    [Fact]
    public void ANeutralFactoryBesideAnOriginFactoryIsReportedAndTwoOriginFactoriesPass()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(Bad, "DCA-TAC-024").Check(Arch(Bad))).Message;

        Assert.Contains("Code declares the neutral factory Of(System.String) beside FromHash with the same parameters", message);
        Assert.DoesNotContain("Label", message);
    }

    private const string PrimitivesBad = "DomainCentric.ArchRules.Tests.Fixtures.Primitives.Bad";
    private const string PrimitivesGood = "DomainCentric.ArchRules.Tests.Fixtures.Primitives.Good";

    [Fact]
    public void BarePrimitivesInTheDomainAreReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => Rule(PrimitivesBad, "DCA-TAC-025").Check(Arch(PrimitivesBad))).Message;

        Assert.DoesNotContain("IsOverdrawn", message);
        Assert.Contains("field _overdraftCount is Int32", message);
        Assert.DoesNotContain("property Closed", message);
        Assert.Contains("property Frozen is Boolean with a public setter", message);
        Assert.Contains("MarkClosed(...) takes Boolean as parameter 1", message);
        Assert.Contains("Restore(...) takes Int32 as parameter 3", message);
        Assert.Contains("Restore(...) takes Boolean as parameter 1", message);
        Assert.DoesNotContain("Restore(...) takes Boolean as parameter 2", message);
        Assert.Contains("field Dormant is a public Boolean anyone may set", message);
        Assert.Contains("property OpenedAt is DateTimeOffset", message);
        Assert.Contains("property Tags is String", message);
        Assert.Contains("property OwnerId is Guid", message);
        Assert.Contains("Rename(...) takes String as parameter 1", message);
        Assert.Contains("Address: property City is String; property Street is String", message);
        Assert.Contains("AccountOpened: property Holder is String", message);
        Assert.DoesNotContain("OccurredOn", message);
        Assert.DoesNotContain("PostalCode:", message);
        Assert.DoesNotContain("AccountId:", message);
        Assert.DoesNotContain("ToString", message);
        Assert.Contains("Presence: enum of Present/Absent names one fact and its negation", message);
    }

    [Fact]
    public void ADomainOfValueObjectsPasses() => Rule(PrimitivesGood, "DCA-TAC-025").Check(Arch(PrimitivesGood));

    /// <summary>
    /// DCA-TAC-025 reads the reconstituting factory by the configured names: a project that names it otherwise lists its
    /// own name, and the default Reconstitute is then a flag argument again.
    /// </summary>
    [Fact]
    public void TheReconstitutingFactoryFollowsTheConfiguredNames()
    {
        var renamed = DcaLayout.ForRootNamespace(PrimitivesGood).WithReconstitutingFactories("Rehydrate");
        var message = Assert.Throws<DcaRuleViolationException>(
            () => new TacticalPatternRules(renamed).Rules.Single(r => r.Id == "DCA-TAC-025")
                .Check(DcaArchitecture.Load(renamed, typeof(TacticalPatternRulesTests).Assembly))).Message;

        Assert.Contains("Reconstitute(...) takes Boolean as parameter 4", message);
    }

    private const string OwnershipBad = "DomainCentric.ArchRules.Tests.Fixtures.Ownership.Bad";
    private const string OwnershipGood = "DomainCentric.ArchRules.Tests.Fixtures.Ownership.Good";

    [Fact]
    public void AnOwnedAggregateWithoutAScopedLookupIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => Rule(OwnershipBad, "DCA-TAC-026").Check(Arch(OwnershipBad))).Message;

        Assert.Contains("IMedicalRecordRepository declares no lookup taking RecordId and PatientId for the owned aggregate", message);
        Assert.Contains("Consent is owned but names no owner id type", message);
    }

    [Fact]
    public void AnOwnedAggregateWithAScopedLookupPasses() => Rule(OwnershipGood, "DCA-TAC-026").Check(Arch(OwnershipGood));

    private const string GatewaysBad = "DomainCentric.ArchRules.Tests.Fixtures.Gateways.Bad";
    private const string GatewaysGood = "DomainCentric.ArchRules.Tests.Fixtures.Gateways.Good";

    /// <summary>
    /// DCA-TAC-027: an aggregate and an entity that hold a domain gateway (the entity in a type argument), a value that
    /// holds one in a static property read from a registry's field, a factory that looks one up, a specification that
    /// builds an implementation and returns it.
    /// </summary>
    [Fact]
    public void AModelTypeThatHoldsOrObtainsADomainGatewayIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(
            () => Rule(GatewaysBad, "DCA-TAC-027").Check(Arch(GatewaysBad))).Message;

        foreach (var offender in new[]
                 {
                     "Policy has field 'rates' holding a domain gateway",
                     "Cover has field 'sources' holding a domain gateway",
                     "Premium has property 'Rates' holding a domain gateway",
                     "obtains a domain gateway from the field",
                     "GatewayRegistry.RiskRates()",
                     "constructs the domain gateway",
                     "InsurableRegion.Rates() returns a domain gateway",
                 })
        {
            Assert.Contains(offender, message);
        }

        Assert.DoesNotContain("Policy.Open", message);
    }

    /// <summary>
    /// An aggregate and a value that take the gateway as a parameter and call it (the value from a closure), a domain
    /// service and a use case that call it.
    /// </summary>
    [Fact]
    public void AGatewayReceivedAsAParameterPasses() => Rule(GatewaysGood, "DCA-TAC-027").Check(Arch(GatewaysGood));

    private const string ModelCutGood = "DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good";
    private const string ModelCutBad = "DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad";

    /// <summary>A model cut into one namespace per aggregate, a shared identity above them and a concept module.</summary>
    [Theory]
    [InlineData("DCA-TAC-028")]
    [InlineData("DCA-TAC-029")]
    [InlineData("DCA-TAC-030")]
    [InlineData("DCA-TAC-031")]
    public void AModelCutAlongAggregatesPasses(string id) => Rule(ModelCutGood, id).Check(Arch(ModelCutGood));

    private static string ModelCutMessage(string id) =>
        Assert.Throws<DcaRuleViolationException>(() => Rule(ModelCutBad, id).Check(Arch(ModelCutBad))).Message;

    /// <summary>DCA-TAC-028: a root loose in the model namespace, two roots in one aggregate namespace.</summary>
    [Fact]
    public void ARootWithoutAPackageOfItsOwnIsReported()
    {
        var message = ModelCutMessage("DCA-TAC-028");
        Assert.Contains("Model.Fine sits directly in the model package", message);
        Assert.Contains("holds several aggregate roots", message);
        Assert.Contains("Loan.Loan, ", message);
        Assert.Contains("Loan.Reservation", message);
        Assert.DoesNotContain("Member.Member", message);
    }

    /// <summary>DCA-TAC-029: an entity outside its root's namespace, one held by two aggregates, one held by none.</summary>
    [Fact]
    public void AnEntityOutsideItsAggregatePackageIsReported()
    {
        var message = ModelCutMessage("DCA-TAC-029");
        Assert.Contains("Member.Renewal is held by the aggregate root in", message);
        Assert.Contains("Loan.Penalty is held by the aggregates of several", message);
        Assert.Contains("Period.Strike is held by no aggregate root", message);
    }

    /// <summary>DCA-TAC-030: aggregates that use each other's identity, entity and value.</summary>
    [Fact]
    public void AnAggregatePackageUsingAnotherIsReported()
    {
        var message = ModelCutMessage("DCA-TAC-030");
        Assert.Contains("Member.Member in", message);
        Assert.Contains("uses " + ModelCutBad + ".Lending.Domain.Model.Loan.LoanId", message);
        Assert.Contains("Loan.Loan in", message);
        Assert.Contains("Member.Renewal of the aggregate package", message);
        Assert.DoesNotContain("Period.", message);
    }

    /// <summary>DCA-TAC-031: a shared value that reaches down into an aggregate namespace.</summary>
    [Fact]
    public void TheModelPackageReachingDownIsReported()
    {
        var message = ModelCutMessage("DCA-TAC-031");
        Assert.Contains("Model.Shelf uses", message);
        Assert.Contains("Member.MemberStatus of the sub-package", message);
    }

    private const string ModelPlacementGood = "DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good";
    private const string ModelPlacementBad = "DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad";

    /// <summary>Events, specifications and factories beside their aggregate; the ones over two aggregates are left to review.</summary>
    [Theory]
    [InlineData("DCA-TAC-032")]
    [InlineData("DCA-TAC-033")]
    [InlineData("DCA-TAC-034")]
    public void ModelTypesWithTheirAggregatePass(string id) => Rule(ModelPlacementGood, id).Check(Arch(ModelPlacementGood));

    private static string ModelPlacementMessage(string id) =>
        Assert.Throws<DcaRuleViolationException>(() => Rule(ModelPlacementBad, id).Check(Arch(ModelPlacementBad))).Message;

    /// <summary>DCA-TAC-032: an event beside the model namespace, an event two aggregates raise.</summary>
    [Fact]
    public void AnEventAwayFromItsRaisingAggregateIsReported()
    {
        var message = ModelPlacementMessage("DCA-TAC-032");
        Assert.Contains("Events.LoanOpened is raised by the aggregate in " + ModelPlacementBad + ".Lending.Domain.Model.Loans but sits in", message);
        Assert.Contains("Model.LendingChanged is raised by the aggregates of several packages", message);
    }

    /// <summary>DCA-TAC-033: a specification over one aggregate in the namespace of another.</summary>
    [Fact]
    public void ASpecificationAwayFromItsAggregateIsReported()
    {
        var message = ModelPlacementMessage("DCA-TAC-033");
        Assert.Contains("Loans.ActiveMemberSpecification is over the aggregate in " + ModelPlacementBad + ".Lending.Domain.Model.Members", message);
    }

    /// <summary>DCA-TAC-034: a factory of one aggregate loose in the model namespace.</summary>
    [Fact]
    public void AFactoryAwayFromItsAggregateIsReported()
    {
        var message = ModelPlacementMessage("DCA-TAC-034");
        Assert.Contains("Model.MemberFactory is a factory of the aggregate in " + ModelPlacementBad + ".Lending.Domain.Model.Members", message);
    }

    private const string RootPortsGood = "DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Good";
    private const string RootPortsBad = "DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad";

    /// <summary>DCA-TAC-035: a repository, a gateway taking the root's id, a read-model store.</summary>
    [Fact]
    public void TheRepositoryAloneCarryingItsRootPasses() => Rule(RootPortsGood, "DCA-TAC-035").Check(Arch(RootPortsGood));

    /// <summary>DCA-TAC-035: two repositories for one root; a repository and a store saving one root.</summary>
    [Fact]
    public void ARootCarriedBySeveralPortsIsReported()
    {
        var message = Assert.Throws<DcaRuleViolationException>(() => Rule(RootPortsBad, "DCA-TAC-035").Check(Arch(RootPortsBad))).Message;
        Assert.Contains("Loans.Loan is taken or returned by 2 output ports: " + RootPortsBad + ".Lending.Application.Shared.ILoanArchive, " + RootPortsBad + ".Lending.Application.Shared.ILoanRepository", message);
        Assert.Contains("Members.Member is taken or returned by 2 output ports:", message);
        Assert.Contains("Shared.IMemberSnapshotStore", message);
    }
}
