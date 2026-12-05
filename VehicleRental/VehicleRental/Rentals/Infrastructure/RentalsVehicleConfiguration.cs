using Microsoft.EntityFrameworkCore;
using VehicleRental.Rentals.Domain;
using VehicleRental.Rentals.Domain.Reservations;

namespace VehicleRental.Rentals.Infrastructure;

internal static class RentalsVehicleConfiguration
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<RentalsVehicle>(b =>
        {
            b.HasKey(v => v.Id);

            b.Property(v => v.Id)
                .ValueGeneratedNever();

            b.Property(v => v.UpdatedAt)
                .IsRequired();

            b.HasOne(x => x.Rental)
                .WithOne()
                .HasForeignKey<Rental>(r => r.CurrentVehicleId);

            b.HasOne(x => x.Reservation)
                .WithOne()
                .HasForeignKey<Reservation>(r => r.CurrentVehicleId);

            b.Property(x => x.Version)
                .IsRowVersion()
                .HasColumnName("xmin")
                .HasColumnType("xid");
        });

        builder.Entity<Rental>(b =>
        {
            // Status and PaymentStatus are derivable from the timestamps; the database guards their consistency.
            // The SQL is kept on single lines so the model does not depend on the file's line endings.
            b.ToTable("Rentals", t =>
            {
                t.HasCheckConstraint(
                    "CK_Rentals_StatusTimestamps",
                    "(\"Status\" = 'Active' AND \"CompletedAt\" IS NULL AND \"CancelledAt\" IS NULL) " +
                    "OR (\"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL AND \"CancelledAt\" IS NULL) " +
                    "OR (\"Status\" = 'Cancelled' AND \"CompletedAt\" IS NULL AND \"CancelledAt\" IS NOT NULL)");

                // A CHECK passes when it evaluates to NULL, so PaymentStatus (nullable) is tested with IS NOT NULL
                // before comparing it; otherwise a completed rental without a payment status would be accepted.
                t.HasCheckConstraint(
                    "CK_Rentals_Payment",
                    "(\"Status\" <> 'Completed' AND \"PaymentStatus\" IS NULL AND \"PaidAt\" IS NULL) " +
                    "OR (\"Status\" = 'Completed' AND \"PaymentStatus\" IS NOT NULL AND \"PaymentStatus\" = 'Paid' AND \"PaidAt\" IS NOT NULL) " +
                    "OR (\"Status\" = 'Completed' AND \"PaymentStatus\" IS NOT NULL AND \"PaymentStatus\" = 'Unpaid' AND \"PaidAt\" IS NULL)");
            });

            b.HasKey(r => r.Id);

            b.Property(r => r.Id)
                .ValueGeneratedNever();

            b.Property(r => r.VehicleId)
                .ValueGeneratedNever();

            b.Property(r => r.CustomerId)
                .ValueGeneratedNever();

            b.Property(r => r.CurrentVehicleId)
                .ValueGeneratedNever();

            b.Property(r => r.StartDate)
                .IsRequired();

            b.Property(r => r.EndDate)
                .IsRequired();

            b.Property(r => r.CreatedAt)
                .IsRequired();

            b.Property(r => r.Status)
                .IsRequired()
                .HasConversion<string>();

            b.ComplexProperty(r => r.Price, price =>
            {
                price.Property(p => p.Amount)
                    .HasColumnName("PriceAmount")
                    .IsRequired();

                price.Property(p => p.Currency)
                    .HasColumnName("PriceCurrency")
                    .IsRequired()
                    .HasConversion<string>();
            });

            b.Property(r => r.PaymentStatus)
                .HasConversion<string>();

            b.Property(r => r.PaidAt);
        });

        builder.Entity<Reservation>(b =>
        {
            b.ToTable("Reservations");

            b.HasKey(r => r.Id);

            b.Property(r => r.Id)
                .ValueGeneratedNever();

            b.Property(r => r.VehicleId)
                .ValueGeneratedNever();

            b.Property(r => r.UserId)
                .ValueGeneratedNever();

            b.Property(r => r.CurrentVehicleId)
                .ValueGeneratedNever();

            b.Property(x => x.Duration)
                .HasConversion(
                    v => v.Value,
                    v => new ReservationDurationInSeconds(v));

            b.Property(r => r.Status)
                .IsRequired()
                .HasConversion<string>();
        });
    }
}