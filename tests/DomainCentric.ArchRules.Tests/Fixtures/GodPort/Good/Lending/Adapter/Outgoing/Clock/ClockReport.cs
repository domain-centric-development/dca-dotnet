using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Application.Shared;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Lending.Adapter.Outgoing.Clock;

/// <summary>An adapter calls both methods of a port no use case calls.</summary>
public sealed class ClockReport
{
    public string Report(IClock clock) => clock.Zone() + clock.Now();
}
