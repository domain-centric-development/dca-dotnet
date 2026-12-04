// ModelCut fixture - DCA-TAC-028 (a root in the model namespace, two roots in one), DCA-TAC-029 (an entity outside its root's namespace, one held by two aggregates, one held by none), DCA-TAC-030 (aggregates using each other), DCA-TAC-031 (the model namespace reaching down).
using System.Collections.Generic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model.Member;

    public readonly record struct MemberId(string Value) : IId;
    public readonly record struct FineId(string Value) : IId;

    public sealed record Shelf(MemberStatus Status) : IValue;

    public sealed class Fine : AggregateRootBase<Fine, FineId>
    {
        private Fine(FineId id) => Id = id;

        public override FineId Id { get; }
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model.Period
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model;

    public sealed record LendingPeriod(int Days) : IValue;

    public sealed class Strike : IEntity<Strike, MemberId>
    {
        internal Strike(MemberId id) => Id = id;

        public MemberId Id { get; }
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model.Loan
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model.Member;

    public readonly record struct LoanId(string Value) : IId;
    public readonly record struct ReservationId(string Value) : IId;
    public readonly record struct RenewalId(string Value) : IId;
    public readonly record struct PenaltyId(string Value) : IId;

    public sealed class Penalty : IEntity<Penalty, PenaltyId>
    {
        internal Penalty(PenaltyId id) => Id = id;

        public PenaltyId Id { get; }
    }

    public sealed class Reservation : AggregateRootBase<Reservation, ReservationId>
    {
        private Reservation(ReservationId id) => Id = id;

        public override ReservationId Id { get; }
    }

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public Renewal? Renewal { get; private set; }

        public Penalty? Penalty { get; private set; }
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model.Member
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model;
    using DomainCentric.ArchRules.Tests.Fixtures.ModelCut.Bad.Lending.Domain.Model.Loan;

    public sealed record MemberStatus(string Value) : IValue;

    public sealed class Renewal : IEntity<Renewal, RenewalId>
    {
        internal Renewal(RenewalId id) => Id = id;

        public RenewalId Id { get; }
    }

    public sealed class Member : AggregateRootBase<Member, MemberId>
    {
        private Member(MemberId id) => Id = id;

        public override MemberId Id { get; }

        public LoanId? LastLoan { get; private set; }

        public Penalty? Penalty { get; private set; }
    }
}
