using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.In;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.ReturnLoan;

public sealed class ReturnLoanUseCase(ILoanStore loans) : IUseCase<string, string>
{
    public Task<string> ExecuteAsync(string input, CancellationToken cancellationToken = default) =>
        Task.FromResult(new[] { input }.Select(l => loans.Find(l)).Single());
}
