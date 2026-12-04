// ModelPlacement fixture - DCA-TAC-032..034 pass: events, specifications and factories in the namespace of their aggregate; an event only a domain service builds, a specification and a factory over two aggregates are not checked.
using System;
using System.Threading.Tasks;
using DomainCentric.BuildingBlocks.Ddd.Tactical;

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model.Loans;
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model.Members;

    public readonly record struct MemberId(string Value) : IId;

    public sealed record LendingClosed(Guid EventId, DateTimeOffset OccurredOn) : IDomainEvent;

    public sealed class LendingDesk : IDomainService
    {
        public LendingClosed Close() => new(Guid.NewGuid(), DateTimeOffset.UtcNow);
    }

    public sealed class BorrowingSpecification
    {
        public bool IsSatisfiedBy(Member member, Loan loan) => member.Id == loan.Borrower;
    }

    public sealed class LoanAndMemberFactory : IFactory
    {
        public (Loan, Member) Open(MemberId member) => (Loan.Open(member), Member.Join(member));
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model.Loans
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model;

    public readonly record struct LoanId(string Value) : IId;

    public sealed record LoanOpened(Guid EventId, DateTimeOffset OccurredOn, LoanId LoanId) : IDomainEvent
    {
        public static LoanOpened Now(LoanId loanId) => new(Guid.NewGuid(), DateTimeOffset.UtcNow, loanId);
    }

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id, MemberId borrower)
        {
            Id = id;
            Borrower = borrower;
        }

        public override LoanId Id { get; }

        public MemberId Borrower { get; }

        public static Loan Open(MemberId borrower)
        {
            var loan = new Loan(new LoanId(Guid.NewGuid().ToString()), borrower);
            loan.RegisterEvent(new LoanOpened(Guid.NewGuid(), DateTimeOffset.UtcNow, loan.Id));
            return loan;
        }
    }

    public sealed class OverdueSpecification : ISpecification<Loan>
    {
        public bool IsSatisfiedBy(Loan candidate) => candidate.Borrower.Value.Length == 0;
    }

    public sealed class LoanFactory : IFactory
    {
        public Task<Loan?> OpenAsync(MemberId borrower) => Task.FromResult<Loan?>(Loan.Open(borrower));
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model.Members
{
    using DomainCentric.ArchRules.Tests.Fixtures.ModelPlacement.Good.Lending.Domain.Model;

    public sealed record MemberJoined(Guid EventId, DateTimeOffset OccurredOn, MemberId MemberId) : IDomainEvent;

    public sealed class Member : AggregateRootBase<Member, MemberId>
    {
        private Member(MemberId id) => Id = id;

        public override MemberId Id { get; }

        public static Member Join(MemberId id)
        {
            var member = new Member(id);
            member.RegisterEvent(new MemberJoined(Guid.NewGuid(), DateTimeOffset.UtcNow, id));
            return member;
        }
    }
}
