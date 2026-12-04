// ModelPlacement fixture - DCA-TAC-032 (an event beside the model, an event two aggregates raise), DCA-TAC-033 (a specification over one aggregate in another's namespace), DCA-TAC-034 (a factory of one aggregate in the model namespace).
using System;
using System.Collections.Generic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Events
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model.Loans;

    public sealed record LoanOpened(Guid EventId, DateTimeOffset OccurredOn, LoanId LoanId) : IDomainEvent
    {
        public static LoanOpened Now(LoanId loanId) => new(Guid.NewGuid(), DateTimeOffset.UtcNow, loanId);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model.Members;

    public readonly record struct MemberId(string Value) : IId;

    public sealed record LendingChanged(Guid EventId, DateTimeOffset OccurredOn) : IDomainEvent;

    public sealed class MemberFactory : IFactory
    {
        public IReadOnlyList<Member> Join(MemberId id) => new[] { Member.Join(id) };
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model.Loans
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Events;
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model;
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model.Members;

    public readonly record struct LoanId(string Value) : IId;

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public static Loan Open()
        {
            var loan = new Loan(new LoanId(Guid.NewGuid().ToString()));
            loan.RegisterEvent(LoanOpened.Now(loan.Id));
            loan.RegisterEvent(new LendingChanged(Guid.NewGuid(), DateTimeOffset.UtcNow));
            return loan;
        }
    }

    public sealed class ActiveMemberSpecification : ISpecification<Member>
    {
        public bool IsSatisfiedBy(Member candidate) => candidate.Id.Value.Length > 0;
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model.Members
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Bad.Lending.Domain.Model;

    public sealed class Member : AggregateRootBase<Member, MemberId>
    {
        private Member(MemberId id) => Id = id;

        public override MemberId Id { get; }

        public static Member Join(MemberId id)
        {
            var member = new Member(id);
            member.RegisterEvent(new LendingChanged(Guid.NewGuid(), DateTimeOffset.UtcNow));
            return member;
        }
    }
}
