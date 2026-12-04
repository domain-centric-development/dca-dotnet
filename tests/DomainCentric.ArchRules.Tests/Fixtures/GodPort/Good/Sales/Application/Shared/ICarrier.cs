using DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Domain.Model;
using DomainCentric.BuildingBlocks.Hexagonal.Ports.Out;

namespace DomainCentric.ArchRules.Tests.Fixtures.GodPort.Good.Sales.Application.Shared;

/// <summary>
/// One carrier among several: its own identity neither links nor splits, and the collection of parcels links with
/// the parcel.
/// </summary>
public interface ICarrier : IOutputPort
{
    CarrierId Id { get; }

    void Hand(Parcel parcel);

    Parcels HandedToday();
}
