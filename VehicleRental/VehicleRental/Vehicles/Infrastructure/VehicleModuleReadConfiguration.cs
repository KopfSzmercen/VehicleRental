using Microsoft.EntityFrameworkCore;
using VehicleRental.Vehicles.Infrastructure.ReadModels;

namespace VehicleRental.Vehicles.Infrastructure;

internal static class VehicleModuleReadConfiguration
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<VehicleReadModel>(b =>
        {
            b.ToTable("Vehicles");

            b.HasKey(v => v.Id);
            b.OwnsOne(x => x.CurrentGeoLocalization);
        });
    }
}