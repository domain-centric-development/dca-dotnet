using System;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Application.Shared;

/// <summary>One method, no domain type: nothing to split.</summary>
public interface IClock : IOutputPort
{
    DateTimeOffset Now();
}
