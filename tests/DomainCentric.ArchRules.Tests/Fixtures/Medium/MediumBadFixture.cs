// Medium fixture - DCA-HEX-023 fails: output ports that hand over the files, streams and sockets as they are.
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;
using DomainCentric.BuildingBlocks.Ddd.Strategic;
using DomainCentric.BuildingBlocks.Ddd.Tactical;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Bad.Lending
{
    [BoundedContext("Lending", Description = "Lends items to members")]
    public static class LendingContext
    {
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Bad.Lending.Domain.Model.Loans
{
    public readonly record struct LoanId(string Value) : IId;

    public sealed class Loan : AggregateRootBase<Loan, LoanId>
    {
        private Loan(LoanId id) => Id = id;

        public override LoanId Id { get; }

        public static Loan Open(LoanId id) => new(id);
    }
}

namespace DomainCentric.ArchRules.Tests.Fixtures.Medium.Bad.Lending.Application.Shared
{
    using DomainCentric.ArchRules.Tests.Fixtures.Medium.Bad.Lending.Domain.Model.Loans;

    /// <summary>Hands over the files, read as they are: the translation is left to the caller.</summary>
    public interface ILoanFiles : IOutputPort
    {
        Task<IReadOnlyList<FileInfo>> LoanFilesAsync();

        DirectoryInfo? Archive(LoanId loan);

        Task WriteAsync(LoanId loan, Stream into);

        Task<IOException?> LastFailureAsync();

        int Count();
    }

    /// <summary>A generic source; the port below binds its type argument to a reader.</summary>
    public interface ISource<T> : IOutputPort
    {
        T Open();
    }

    /// <summary>A reader handed through an inherited method, a writer taken, a socket returned.</summary>
    public interface IMemberText : ISource<StreamReader>
    {
        void Flush(TextWriter[] logs);

        Socket Connection();
    }
}
