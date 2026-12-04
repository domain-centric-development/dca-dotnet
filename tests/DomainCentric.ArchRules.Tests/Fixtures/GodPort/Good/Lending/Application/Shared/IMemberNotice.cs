using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;

/// <summary>Called by one use case only, its methods form one group.</summary>
public interface IMemberNotice : IOutputPort
{
    void Send(string member, string text);

    void Withdraw(string member);
}
