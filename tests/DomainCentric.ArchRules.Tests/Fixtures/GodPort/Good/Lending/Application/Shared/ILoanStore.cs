using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;

/// <summary>One group: the use cases share Find; Purge is called by no use case and is in no group.</summary>
public interface ILoanStore : IOutputPort
{
    void Save(string loan);

    string Find(string loan);

    void Purge();
}
