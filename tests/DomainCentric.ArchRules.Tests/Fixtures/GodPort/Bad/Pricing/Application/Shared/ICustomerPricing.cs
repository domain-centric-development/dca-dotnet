using System.Threading.Tasks;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad.Pricing.Domain.Model;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad.Pricing.Application.Shared;

/// <summary>Two concepts in one port: the customers and the prices share no domain type.</summary>
public interface ICustomerPricing : IOutputPort
{
    Task<Customer?> FindCustomerAsync(CustomerId id);

    Task SaveCustomerAsync(Customer customer);

    Price PriceOf(string sku);

    long Count();
}
