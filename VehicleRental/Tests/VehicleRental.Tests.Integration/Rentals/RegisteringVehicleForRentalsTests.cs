using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using VehicleRental.Persistence;
using VehicleRental.Rentals.Domain;
using VehicleRental.Vehicles.Endpoints;

namespace VehicleRental.Tests.Integration.Rentals;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class RegisteringVehicleForRentalsTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenVehicleCreatedThroughHttp_VehicleCreatedIntegrationEvent_ShouldRegisterItForRentals()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", new CreateVehicleEndpoint.Request
        {
            Name = "Test Car",
            RegistrationNumber = "TEST1234",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 50.0,
                Longitude = 19.0
            }
        });
        response.EnsureSuccessStatusCode();
        var vehicleId = await response.Content.ReadFromJsonAsync<Guid>();

        // Assert: the event is handled in the background, after the response has been sent.
        var rentalsVehicle = await WaitForRentalsVehicleAsync(vehicleId);

        rentalsVehicle.ShouldNotBeNull();
        rentalsVehicle.Reservation.ShouldBeNull();
        rentalsVehicle.Rental.ShouldBeNull();

        await using var scope = testWebApplication.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var vehicle = await dbContext.Vehicles.AsNoTracking().SingleAsync(v => v.Id == vehicleId);

        rentalsVehicle.UpdatedAt.ShouldBe(vehicle.CreatedAt);
    }

    private async Task<RentalsVehicle?> WaitForRentalsVehicleAsync(Guid vehicleId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            await using var scope = testWebApplication.Services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var rentalsVehicle = await dbContext.RentalVehicles
                .AsNoTracking()
                .Include(x => x.Reservation)
                .Include(x => x.Rental)
                .SingleOrDefaultAsync(x => x.Id == vehicleId);

            if (rentalsVehicle is not null) return rentalsVehicle;

            await Task.Delay(100);
        }

        return null;
    }
}
