using DomainCentric.BuildingBlocks.Ddd.Tactical;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Domain.Model;

public sealed record Order(string Customer);

public sealed record OrderId(string Value);

public sealed record Sku(string Value);

public sealed record Price(long Cents);

public readonly record struct CarrierId(string Value) : IId;

public sealed record Parcel(string Label);

/// <summary>A first-class collection: the parcels of one hand-over.</summary>
public sealed record Parcels(System.Collections.Generic.IReadOnlyList<Parcel> Items);
