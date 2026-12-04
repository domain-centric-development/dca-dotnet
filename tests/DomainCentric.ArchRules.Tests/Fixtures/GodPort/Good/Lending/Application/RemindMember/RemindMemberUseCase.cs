using System.Threading;
using System.Threading.Tasks;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.In;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.RemindMember;

public sealed class RemindMemberUseCase(IMemberNotice notice) : IUseCase<string, string>
{
    public Task<string> ExecuteAsync(string input, CancellationToken cancellationToken = default)
    {
        notice.Withdraw(input);
        notice.Send(input, "due");
        return Task.FromResult(input);
    }
}
