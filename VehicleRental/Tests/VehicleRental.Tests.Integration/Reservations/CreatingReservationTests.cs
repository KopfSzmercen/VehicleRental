using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using VehicleRental.Persistence;
using VehicleRental.Rentals.Domain.Reservations;
using VehicleRental.Rentals.Endpoints;
using VehicleRental.Rentals.Endpoints.Reservations;

namespace VehicleRental.Tests.Integration.Reservations;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class CreatingReservationTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenValidRequestAndUserIsSignedIn_CreateReservation_ShouldSucceed()
    {
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        var response = await client.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));
        response.EnsureSuccessStatusCode();

        using (var assertScope = testWebApplication.Services.CreateScope())
        {
            var scopedServices = assertScope.ServiceProvider;
            var dbContext = scopedServices.GetRequiredService<AppDbContext>();

            var rentalVehicle = await dbContext.RentalVehicles
                .Where(rv => rv.Id == vehicleId)
                .Include(x => x.Reservation)
                .SingleAsync();

            rentalVehicle.Reservation.ShouldNotBeNull();
        }
    }

    [Fact]
    public async Task GivenVehicleInVerification_CreateReservation_ShouldReturnBadRequestAndNotSaveReservation()
    {
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedVehicleInVerificationAsync();

        var response = await client.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle is not available for rental.");

        using (var assertScope = testWebApplication.Services.CreateScope())
        {
            var dbContext = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

            var rentalVehicle = await dbContext.RentalVehicles
                .Where(rv => rv.Id == vehicleId)
                .Include(x => x.Reservation)
                .SingleAsync();

            rentalVehicle.Reservation.ShouldBeNull();
        }
    }

    [Fact]
    public async Task GivenVehicleWithExpiredReservation_CreateReservation_ShouldSucceedAndStoreOldOneAsExpired()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var previousOwnerId = await testWebApplication.GetUserIdAsync("admin@admin.com");
        var expiredReservationId = await testWebApplication.SeedExpiredReservationAsync(vehicleId, previousOwnerId);

        // Act
        var response = await client.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var newReservationId = await response.Content.ReadFromJsonAsync<Guid>();

        var expiredReservation = await testWebApplication.GetReservationAsync(expiredReservationId);
        expiredReservation.Status.ShouldBe(ReservationStatus.Expired);
        expiredReservation.CurrentVehicleId.ShouldBeNull();

        var newReservation = await testWebApplication.GetReservationAsync(newReservationId);
        newReservation.Status.ShouldBe(ReservationStatus.Active);
        newReservation.CurrentVehicleId.ShouldBe(vehicleId);
    }

    [Fact]
    public async Task GivenCustomerHasUnpaidRental_CreateReservation_ShouldReturnBadRequestAndNotSaveReservation()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        await testWebApplication.CreateUnpaidRentalAsync(client, await testWebApplication.SeedAvailableVehicleAsync());
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Customer has unpaid rentals.");

        using var assertScope = testWebApplication.Services.CreateScope();
        var dbContext = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var rentalVehicle = await dbContext.RentalVehicles
            .Where(rv => rv.Id == vehicleId)
            .Include(x => x.Reservation)
            .SingleAsync();

        rentalVehicle.Reservation.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(59)]
    [InlineData(86401)]
    public async Task GivenDurationOutsideAllowedRange_CreateReservation_ShouldReturnValidationProblem(
        int durationInSeconds)
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/reservations",
            ValidRequestFor(vehicleId) with { DurationInSeconds = durationInSeconds });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["DurationInSeconds"]);
        problem.Errors["DurationInSeconds"].ShouldBe(["Duration must be between 60 and 86400 seconds."]);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(86400)]
    public async Task GivenDurationAtAllowedBoundary_CreateReservation_ShouldSucceed(int durationInSeconds)
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/reservations",
            ValidRequestFor(vehicleId) with { DurationInSeconds = durationInSeconds });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenMissingVehicleIdAndStartDate_CreateReservation_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);

        // Act
        var response = await client.PostAsJsonAsync("/reservations", new { DurationInSeconds = 3600 });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["VehicleId", "StartDate"], ignoreOrder: true);
        problem.Errors["VehicleId"].ShouldBe(["Vehicle ID is required."]);
        problem.Errors["StartDate"].ShouldBe(["Start date is required.", "Start date must be in the future."]);
    }

    [Fact]
    public async Task GivenStartDateInThePast_CreateReservation_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/reservations",
            ValidRequestFor(vehicleId) with { StartDate = DateTimeOffset.UtcNow.AddMinutes(-1) });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["StartDate"]);
        problem.Errors["StartDate"].ShouldBe(["Start date must be in the future."]);
    }

    [Fact]
    public async Task GivenStartDateMoreThanSevenDaysAhead_CreateReservation_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/reservations",
            ValidRequestFor(vehicleId) with { StartDate = DateTimeOffset.UtcNow.AddDays(7).AddMinutes(5) });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["StartDate"]);
        problem.Errors["StartDate"].ShouldBe(["Start date must be at most 7 days in the future."]);
    }

    [Fact]
    public async Task GivenStartDateAtEndOfCalendar_CreateReservation_ShouldReturnValidationProblemAndNotSaveReservation()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/reservations",
            ValidRequestFor(vehicleId) with
            {
                StartDate = new DateTimeOffset(9999, 12, 31, 23, 0, 0, TimeSpan.Zero),
                DurationInSeconds = 86400
            });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["StartDate"]);
        problem.Errors["StartDate"].ShouldBe(["Start date must be at most 7 days in the future."]);

        using var assertScope = testWebApplication.Services.CreateScope();
        var dbContext = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await dbContext.Set<Reservation>().CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task GivenStartDateJustUnderSevenDaysAhead_CreateReservation_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync(
            "/reservations",
            ValidRequestFor(vehicleId) with
            {
                StartDate = DateTimeOffset.UtcNow.AddDays(7).AddMinutes(-5),
                DurationInSeconds = 86400
            });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenVehicleNotRegisteredForRentals_CreateReservation_ShouldReturnBadRequest()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);

        // Act
        var response = await client.PostAsJsonAsync("/reservations", ValidRequestFor(Guid.NewGuid()));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle not found.");
    }

    [Fact]
    public async Task GivenVehicleReservedByAnotherClient_CreateReservation_ShouldReturnBadRequest()
    {
        // Arrange
        var owner = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var otherClient = await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        var ownerResponse = await owner.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));
        ownerResponse.EnsureSuccessStatusCode();
        var ownerReservationId = await ownerResponse.Content.ReadFromJsonAsync<Guid>();

        // Act
        var response = await otherClient.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle is already reserved.");
        (await testWebApplication.GetReservationAsync(ownerReservationId)).Status.ShouldBe(ReservationStatus.Active);
    }

    [Fact]
    public async Task GivenVehicleIsRented_CreateReservation_ShouldReturnBadRequestAndNotSaveReservation()
    {
        // Arrange
        var renter = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var otherClient = await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddMinutes(3);

        (await renter.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddHours(1)
        })).EnsureSuccessStatusCode();

        // Act
        var response = await otherClient.PostAsJsonAsync("/reservations", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle is already rented.");

        using var assertScope = testWebApplication.Services.CreateScope();
        var dbContext = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await dbContext.Set<Reservation>().CountAsync()).ShouldBe(0);
    }

    [Theory]
    [InlineData("not-a-date")]
    [InlineData("9999-12-31T23:59:59-01:00")]
    public async Task GivenUnparseableStartDate_CreateReservation_ShouldReturnBadRequestAndNotSaveReservation(
        string startDate)
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var body = $$"""{"vehicleId":"{{vehicleId}}","startDate":"{{startDate}}","durationInSeconds":3600}""";

        // Act
        var response = await client.PostAsync(
            "/reservations",
            new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>())
            .ShouldBe("Failed to read parameter \"Request request\" from the request body as JSON.");

        using var assertScope = testWebApplication.Services.CreateScope();
        var dbContext = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await dbContext.Set<Reservation>().CountAsync()).ShouldBe(0);
    }

    private static CreateReservationEndpoint.Request ValidRequestFor(Guid vehicleId)
    {
        return new CreateReservationEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = DateTimeOffset.Now.AddMinutes(3),
            DurationInSeconds = 3600
        };
    }
}
