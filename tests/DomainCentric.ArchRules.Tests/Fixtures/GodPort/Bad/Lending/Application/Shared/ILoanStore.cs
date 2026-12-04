using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad.Lending.Application.Shared;

/// <summary>Two ports in one: the loans' persistence and the member notice, no use case calls both.</summary>
public interface ILoanStore : IOutputPort
{
    void Save(string loan);

    string Find(string loan);

    void NotifyMember(string member, string text);

    void Purge();
}
