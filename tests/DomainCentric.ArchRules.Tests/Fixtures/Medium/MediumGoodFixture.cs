// Medium fixture - DCA-HEX-023 passes: a repository speaking the model, its adapter reading the files, a port that
// inherits the platform's Dispose.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DomainCentric.BuildingBlocks.Ddd.Strategic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending
{
    [BoundedContext("Lending", Description = "Lends items to members")]
    public static class LendingContext
    {
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending.Domain.Model.Loans
{
    public readonly record struct LoanId(string Value) : IId;

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public static Loan Open(LoanId id) => new(id);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending.Application.Shared
{
    using DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending.Domain.Model.Loans;

    /// <summary>A repository that speaks the model: the adapter behind it reads the files.</summary>
    public interface ILoanRepository : IRepository<Loan, LoanId>
    {
        Task<IReadOnlyList<Loan>> AllAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>Disposable through the platform's own interfaces; their Dispose is not the port's signature.</summary>
    public interface ILoanExport : IOutputPort, IDisposable, IAsyncDisposable
    {
        Task ExportAsync(IReadOnlyList<LoanId> loans);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending.Adapter.Outgoing.Files
{
    using DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending.Application.Shared;
    using DomainCentric.ArchRules.Tests.Fixtures.Medium.Good.Lending.Domain.Model.Loans;

    /// <summary>The adapter reads the medium and returns the model.</summary>
    public sealed class FileLoans : ILoanRepository
    {
        private readonly DirectoryInfo _directory;

        public FileLoans(DirectoryInfo directory) => _directory = directory;

        public Task<IReadOnlyList<Loan>> AllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Loan>>(_directory.GetFiles().Select(f => Loan.Open(new LoanId(f.Name))).ToList());

        public async Task<Loan?> FindByIdAsync(LoanId id, CancellationToken cancellationToken = default) =>
            (await AllAsync(cancellationToken)).FirstOrDefault(l => l.Id == id);

        public Task<Loan> SaveAsync(Loan aggregate, CancellationToken cancellationToken = default)
        {
            File.WriteAllText(Path.Combine(_directory.FullName, aggregate.Id.Value), string.Empty);
            return Task.FromResult(aggregate);
        }

        public Task DeleteByIdAsync(LoanId id, CancellationToken cancellationToken = default)
        {
            File.Delete(Path.Combine(_directory.FullName, id.Value));
            return Task.CompletedTask;
        }
    }
}
