using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VehicleRental.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCheckConstraintsToRentals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Rentals_Payment",
                table: "Rentals",
                sql: "(\"Status\" <> 'Completed' AND \"PaymentStatus\" IS NULL AND \"PaidAt\" IS NULL) OR (\"Status\" = 'Completed' AND \"PaymentStatus\" IS NOT NULL AND \"PaymentStatus\" = 'Paid' AND \"PaidAt\" IS NOT NULL) OR (\"Status\" = 'Completed' AND \"PaymentStatus\" IS NOT NULL AND \"PaymentStatus\" = 'Unpaid' AND \"PaidAt\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Rentals_StatusTimestamps",
                table: "Rentals",
                sql: "(\"Status\" = 'Active' AND \"CompletedAt\" IS NULL AND \"CancelledAt\" IS NULL) OR (\"Status\" = 'Completed' AND \"CompletedAt\" IS NOT NULL AND \"CancelledAt\" IS NULL) OR (\"Status\" = 'Cancelled' AND \"CompletedAt\" IS NULL AND \"CancelledAt\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Rentals_Payment",
                table: "Rentals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Rentals_StatusTimestamps",
                table: "Rentals");
        }
    }
}
