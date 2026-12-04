using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;

/// <summary>Only an adapter calls it: no use case selects it.</summary>
public interface IClock : IOutputPort
{
    long Now();

    string Zone();
}
