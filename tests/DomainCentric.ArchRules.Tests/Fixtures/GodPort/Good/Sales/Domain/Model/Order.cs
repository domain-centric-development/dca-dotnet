namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Domain.Model;

public sealed record Order(string Customer);

public sealed record OrderId(string Value);

public sealed record Sku(string Value);

public sealed record Price(long Cents);
