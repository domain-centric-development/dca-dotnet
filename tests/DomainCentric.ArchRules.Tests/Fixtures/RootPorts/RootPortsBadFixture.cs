// RootPorts fixture - DCA-TAC-035 fails: two repositories for one root, a repository and a store saving one root.
using System.Collections.Generic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad.Lending.Domain.Model.Loans
{
    public readonly record struct LoanId(string Value) : IId;

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public static Loan Open(LoanId id) => new(id);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad.Lending.Domain.Model.Members
{
    public readonly record struct MemberId(string Value) : IId;

    public sealed class Member : AggregateRootBase<Member, MemberId>
    {
        private Member(MemberId id) => Id = id;

        public override MemberId Id { get; }

        public static Member Join(MemberId id) => new(id);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad.Lending.Application.Shared
{
    using DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad.Lending.Domain.Model.Loans;
    using DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad.Lending.Domain.Model.Members;

    public interface ILoanRepository : IRepository<Loan, LoanId>
    {
    }

    /// <summary>A second repository for the same root.</summary>
    public interface ILoanArchive : IRepository<Loan, LoanId>
    {
        IReadOnlyList<Loan> Archived();
    }

    public interface IMemberRepository : IRepository<Member, MemberId>
    {
    }

    /// <summary>A store that saves the same root its repository saves.</summary>
    public interface IMemberSnapshotStore : IStore
    {
        void Record(Member member);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Bad.Lending
{
    [DomainCentric.BuildingBlocks.Ddd.Strategic.BoundedContext("Lending", Description = "Fixture context")]
    public static class LendingContext
    {
    }
}
