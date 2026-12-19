using VehicleRental.Common.Pagination;
using VehicleRental.Vehicles.Domain;

namespace VehicleRental.Vehicles.Infrastructure.ReadModels;

internal sealed record VehicleReadModel : IEntityWithId
{
    public string Name { get; init; } = null!;

    public string RegistrationNumber { get; init; } = null!;

    public DateTime CreatedAt { get; init; }

    public DateTime? UpdatedAt { get; init; }

    public GeoLocalization? CurrentGeoLocalization { get; init; }
    public Guid Id { get; init; }
}