namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Bad.Pricing.Domain.Model;

public sealed record Customer(string Name);

public sealed record CustomerId(string Value);

public sealed record Price(long Cents);
