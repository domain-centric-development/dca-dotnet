using System.Threading;
using System.Threading.Tasks;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.In;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.OpenLoan;

public sealed class OpenLoanUseCase(ILoanStore loans) : IUseCase<string, string>
{
    public async Task<string> ExecuteAsync(string input, CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        loans.Save(input);
        return loans.Find(input);
    }
}
