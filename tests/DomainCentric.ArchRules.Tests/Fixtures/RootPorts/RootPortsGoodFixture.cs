// RootPorts fixture - DCA-TAC-035 passes: a repository, a gateway taking the root's id only, a read-model store.
using System.Collections.Generic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Good.Lending.Domain.Model.Loans
{
    public readonly record struct LoanId(string Value) : IId;

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public static Loan Open(LoanId id) => new(id);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Good.Lending.Application.Shared
{
    using DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Good.Lending.Domain.Model.Loans;

    public interface ILoanRepository : IRepository<Loan, LoanId>
    {
    }

    /// <summary>A gateway that takes the root's id only.</summary>
    public interface IReminderGateway : IOutputPort
    {
        void Remind(LoanId loan);
    }

    /// <summary>A read model: no aggregate root.</summary>
    public sealed record LoanOverview(IReadOnlyList<string> Loans);

    /// <summary>A read-model store.</summary>
    public interface ILoanOverviewStore : IStore
    {
        LoanOverview? Overview();
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.RootPorts.Good.Lending
{
    [DomainCentric.BuildingBlocks.Ddd.Strategic.BoundedContext("Lending", Description = "Fixture context")]
    public static class LendingContext
    {
    }
}
