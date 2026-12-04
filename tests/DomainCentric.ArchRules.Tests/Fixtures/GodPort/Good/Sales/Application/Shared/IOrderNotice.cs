using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Domain.Model;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Application.Shared;

/// <summary>A member naming no domain type is in no group: it neither links nor splits.</summary>
public interface IOrderNotice : IOutputPort
{
    long Pending { get; }

    void Send(Order order);
}
