using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using VehicleRental.Persistence;
using VehicleRental.Rentals.Endpoints;

namespace VehicleRental.Tests.Integration.Rentals;

// The rental status and payment status are derivable from the timestamps; these tests prove
// the database itself rejects a row in which they contradict each other.
[Collection(nameof(IntegrationTestsCollectionFixture))]
public class RentalsCheckConstraintsTests(TestWebApplication testWebApplication) : IDisposable
{
    private const string CheckViolation = "23514";

    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Theory]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Completed', "PaymentStatus" = 'Unpaid' WHERE "Id" = @id""", "CK_Rentals_StatusTimestamps")]
    [InlineData("""UPDATE "Rentals" SET "CompletedAt" = now() WHERE "Id" = @id""", "CK_Rentals_StatusTimestamps")]
    [InlineData("""UPDATE "Rentals" SET "CancelledAt" = now() WHERE "Id" = @id""", "CK_Rentals_StatusTimestamps")]
    [InlineData("""UPDATE "Rentals" SET "PaymentStatus" = 'Paid', "PaidAt" = now() WHERE "Id" = @id""", "CK_Rentals_Payment")]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Completed', "CompletedAt" = now() WHERE "Id" = @id""", "CK_Rentals_Payment")]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Completed', "CompletedAt" = now(), "PaymentStatus" = 'Unpaid', "PaidAt" = now() WHERE "Id" = @id""", "CK_Rentals_Payment")]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Completed', "CompletedAt" = now(), "PaymentStatus" = 'Paid' WHERE "Id" = @id""", "CK_Rentals_Payment")]
    public async Task GivenActiveRental_InconsistentUpdate_ShouldBeRejectedByDatabase(string sql, string constraint)
    {
        // Arrange
        var rentalId = await CreateActiveRentalAsync();

        // Act
        var exception = await Should.ThrowAsync<PostgresException>(() => ExecuteAsync(sql, rentalId));

        // Assert
        exception.SqlState.ShouldBe(CheckViolation);
        exception.ConstraintName.ShouldBe(constraint);
    }

    [Theory]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Completed', "CompletedAt" = now(), "PaymentStatus" = 'Paid', "PaidAt" = now(), "CurrentVehicleId" = NULL WHERE "Id" = @id""")]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Completed', "CompletedAt" = now(), "PaymentStatus" = 'Unpaid', "CurrentVehicleId" = NULL WHERE "Id" = @id""")]
    [InlineData("""UPDATE "Rentals" SET "Status" = 'Cancelled', "CancelledAt" = now(), "CurrentVehicleId" = NULL WHERE "Id" = @id""")]
    public async Task GivenActiveRental_ConsistentUpdate_ShouldBeAccepted(string sql)
    {
        // Arrange
        var rentalId = await CreateActiveRentalAsync();

        // Act
        var affectedRows = await ExecuteAsync(sql, rentalId);

        // Assert
        affectedRows.ShouldBe(1);
    }

    private async Task<Guid> CreateActiveRentalAsync()
    {
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddMinutes(3);

        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddHours(1)
        });
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<Guid>();
    }

    private async Task<int> ExecuteAsync(string sql, Guid rentalId)
    {
        await using var scope = testWebApplication.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await dbContext.Database.ExecuteSqlRawAsync(sql, new NpgsqlParameter("id", rentalId));
    }
}
