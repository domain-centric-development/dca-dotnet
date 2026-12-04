using System.Threading;
using System.Threading.Tasks;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad.Lending.Application.Shared;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.In;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad.Lending.Application.RemindMember;

public sealed class RemindMemberUseCase(ILoanStore loans) : IUseCase<string, string>
{
    public Task<string> ExecuteAsync(string input, CancellationToken cancellationToken = default)
    {
        loans.NotifyMember(input, "due");
        return Task.FromResult(input);
    }
}
