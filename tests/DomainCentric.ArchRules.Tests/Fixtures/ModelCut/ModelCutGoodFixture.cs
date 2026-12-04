// ModelCut fixture - DCA-TAC-028..031 pass: one namespace per aggregate, a shared identity in the model namespace, a concept module both may use.
using System.Collections.Generic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model
{
    public readonly record struct MemberId(string Value) : IId;
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model.Period
{
    public sealed record LendingPeriod(int Days) : IValue;
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model.Loan
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model;
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model.Period;

    public readonly record struct LoanId(string Value) : IId;
    public readonly record struct RenewalId(string Value) : IId;

    public sealed class Renewal : IEntity<Renewal, RenewalId>
    {
        internal Renewal(RenewalId id) => Id = id;

        public RenewalId Id { get; }
    }

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public MemberId? Borrower { get; private set; }

        public IReadOnlyList<Renewal> Renewals { get; } = new List<Renewal>();

        public LendingPeriod? Period { get; private set; }
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model.Member
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Good.Lending.Domain.Model;

    public sealed class Member : AggregateRootBase<Member, MemberId>
    {
        private Member(MemberId id) => Id = id;

        public override MemberId Id { get; }
    }
}
