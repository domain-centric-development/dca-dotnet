using System.Collections.Generic;
using System.Threading.Tasks;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Domain.Model;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Application.Shared;

/// <summary>One aggregate's persistence: every method names the order.</summary>
public interface IOrderRepository : IOutputPort
{
    Task SaveAsync(Order order);

    Task<Order?> FindByIdAsync(OrderId id);

    Task<IReadOnlyList<Order>> FindAllAsync();

    Task<IReadOnlyList<Order>> FindByCustomerAsync(string customer);
}
