using System.Collections.Generic;
using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Domain.Model;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Application.Shared;

/// <summary>Overloads of one lookup name the same types and are linked.</summary>
public interface IPriceLookup : IOutputPort
{
    Price PriceOf(Sku sku);

    IReadOnlyDictionary<Sku, Price> PriceOf(IReadOnlyList<Sku> skus);
}
