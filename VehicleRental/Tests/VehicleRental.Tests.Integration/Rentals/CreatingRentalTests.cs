using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using VehicleRental.Persistence;
using VehicleRental.Rentals.Domain;
using VehicleRental.Rentals.Domain.Reservations;
using VehicleRental.Rentals.Endpoints;
using VehicleRental.Rentals.Endpoints.Reservations;

namespace VehicleRental.Tests.Integration.Rentals;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class CreatingRentalTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenValidRequestAndUserIsSignedIn_CreateRental_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenVehicleInVerification_CreateRental_ShouldReturnBadRequestAndNotSaveRental()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedVehicleInVerificationAsync();

        // Act
        var response = await client.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle is not available for rental.");

        using (var assertScope = testWebApplication.Services.CreateScope())
        {
            var dbContext = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

            var rentalVehicle = await dbContext.RentalVehicles
                .Where(rv => rv.Id == vehicleId)
                .Include(x => x.Rental)
                .SingleAsync();

            rentalVehicle.Rental.ShouldBeNull();
        }
    }

    [Fact]
    public async Task GivenOwnerRentsReservedVehicleInsideWindow_CreateRental_ShouldFulfilReservation()
    {
        // Arrange
        var owner = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var reservationStart = DateTimeOffset.UtcNow.AddMinutes(3);
        var reservationId = await ReserveAsync(owner, vehicleId, reservationStart);

        // Act
        var response = await owner.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = reservationStart.AddMinutes(10),
            EndDate = reservationStart.AddDays(1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rentalId = await response.Content.ReadFromJsonAsync<Guid>();

        var reservation = await testWebApplication.GetReservationAsync(reservationId);
        reservation.Status.ShouldBe(ReservationStatus.Fulfilled);
        reservation.CurrentVehicleId.ShouldBeNull();

        var rentalVehicle = await LoadRentalsVehicleAsync(vehicleId);
        rentalVehicle.Rental.ShouldNotBeNull();
        rentalVehicle.Rental.Id.ShouldBe(rentalId);
        rentalVehicle.Reservation.ShouldBeNull();
    }

    [Fact]
    public async Task GivenOwnerRentsReservedVehicleOutsideWindow_CreateRental_ShouldReturnBadRequestAndChangeNothing()
    {
        // Arrange
        var owner = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var reservationStart = DateTimeOffset.UtcNow.AddMinutes(3);
        var reservationId = await ReserveAsync(owner, vehicleId, reservationStart);

        // Act
        var response = await owner.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = reservationStart.AddHours(2),
            EndDate = reservationStart.AddDays(1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>())
            .ShouldBe("Rental must start within the reservation window.");

        (await testWebApplication.GetReservationAsync(reservationId)).Status.ShouldBe(ReservationStatus.Active);

        var rentalVehicle = await LoadRentalsVehicleAsync(vehicleId);
        rentalVehicle.Rental.ShouldBeNull();
        rentalVehicle.Reservation.ShouldNotBeNull();
        rentalVehicle.Reservation.Id.ShouldBe(reservationId);
    }

    [Fact]
    public async Task GivenVehicleReservedByAnotherClient_CreateRental_ShouldReturnBadRequest()
    {
        // Arrange
        var owner = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var otherClient = await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var reservationStart = DateTimeOffset.UtcNow.AddMinutes(3);
        await ReserveAsync(owner, vehicleId, reservationStart);

        // Act
        var response = await otherClient.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = reservationStart.AddMinutes(10),
            EndDate = reservationStart.AddDays(1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle is reserved.");
        (await LoadRentalsVehicleAsync(vehicleId)).Rental.ShouldBeNull();
    }

    [Fact]
    public async Task GivenValidRequest_CreateRental_ShouldStoreRentalPricedPerStartedHour()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddMinutes(3);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddMinutes(90)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var rental = (await LoadRentalsVehicleAsync(vehicleId)).Rental;
        rental.ShouldNotBeNull();
        rental.Price.ShouldBe(new Money(20, Currency.USD));
    }

    [Fact]
    public async Task GivenWalletBalanceLowerThanPrice_CreateRental_ShouldReturnBadRequestAndNotSaveRental()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddMinutes(3);
        testWebApplication.PaymentGateway.Balance = new Money(19, Currency.USD);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddMinutes(90)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Insufficient wallet balance.");
        (await LoadRentalsVehicleAsync(vehicleId)).Rental.ShouldBeNull();
    }

    [Fact]
    public async Task GivenCustomerHasUnpaidRental_CreateRental_ShouldReturnBadRequestAndNotSaveRental()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        await testWebApplication.CreateUnpaidRentalAsync(client, await testWebApplication.SeedAvailableVehicleAsync());
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        // Act
        var response = await client.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Customer has unpaid rentals.");
        (await LoadRentalsVehicleAsync(vehicleId)).Rental.ShouldBeNull();
    }

    [Fact]
    public async Task GivenPaymentGatewayIsUnavailable_CreateRental_ShouldReturnServiceUnavailableAndNotSaveRental()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        testWebApplication.PaymentGateway.IsUnavailable = true;

        // Act
        var response = await client.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Payment gateway is unavailable.");
        (await LoadRentalsVehicleAsync(vehicleId)).Rental.ShouldBeNull();
    }

    [Fact]
    public async Task GivenEmptyRequest_CreateRental_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new { });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["VehicleId", "StartDate", "EndDate"], ignoreOrder: true);
        problem.Errors["VehicleId"].ShouldBe(["Vehicle ID is required."]);
        problem.Errors["StartDate"].ShouldBe(["Start date is required.", "Start date must be in the future."]);
        problem.Errors["EndDate"].ShouldBe(["End date is required.", "End date must be after start date."]);
    }

    [Fact]
    public async Task GivenStartDateInThePastAndEndDateBeforeStartDate_CreateRental_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddMinutes(-1);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddMinutes(-1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["StartDate", "EndDate"], ignoreOrder: true);
        problem.Errors["StartDate"].ShouldBe(["Start date must be in the future."]);
        problem.Errors["EndDate"].ShouldBe(["End date must be after start date."]);
    }

    [Fact]
    public async Task GivenStartDateMoreThanSevenDaysAhead_CreateRental_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddDays(7).AddMinutes(5);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddHours(1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["StartDate"]);
        problem.Errors["StartDate"].ShouldBe(["Start date must be at most 7 days in the future."]);
    }

    [Fact]
    public async Task GivenStartDateAtEndOfCalendar_CreateRental_ShouldReturnValidationProblemAndNotSaveRental()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = new DateTimeOffset(9999, 12, 31, 0, 0, 0, TimeSpan.Zero);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddHours(1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["StartDate"]);
        problem.Errors["StartDate"].ShouldBe(["Start date must be at most 7 days in the future."]);
        (await LoadRentalsVehicleAsync(vehicleId)).Rental.ShouldBeNull();
    }

    [Fact]
    public async Task GivenStartDateJustUnderSevenDaysAhead_CreateRental_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddDays(7).AddMinutes(-5);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddHours(1)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenVehicleNotRegisteredForRentals_CreateRental_ShouldReturnBadRequest()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", ValidRequestFor(Guid.NewGuid()));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle not found.");
    }

    [Fact]
    public async Task GivenRentalShorterThanOneMinute_CreateRental_ShouldReturnBadRequestAndNotSaveRental()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var startDate = DateTimeOffset.UtcNow.AddMinutes(3);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            EndDate = startDate.AddSeconds(59)
        });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Rental duration must be at least 60 seconds.");
        (await LoadRentalsVehicleAsync(vehicleId)).Rental.ShouldBeNull();
    }

    [Fact]
    public async Task GivenVehicleIsAlreadyRented_CreateRental_ShouldReturnBadRequest()
    {
        // Arrange
        var renter = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var otherClient = await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();

        var firstResponse = await renter.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));
        firstResponse.EnsureSuccessStatusCode();
        var firstRentalId = await firstResponse.Content.ReadFromJsonAsync<Guid>();

        // Act
        var response = await otherClient.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle is already rented.");
        (await LoadRentalsVehicleAsync(vehicleId)).Rental!.Id.ShouldBe(firstRentalId);
    }

    [Fact]
    public async Task GivenVehicleWithExpiredReservationOfAnotherClient_CreateRental_ShouldSucceedAndStoreReservationAsExpired()
    {
        // Arrange
        var client = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);
        var previousOwnerId = await testWebApplication.GetUserIdAsync("admin@admin.com");
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var expiredReservationId = await testWebApplication.SeedExpiredReservationAsync(vehicleId, previousOwnerId);

        // Act
        var response = await client.PostAsJsonAsync("/rentals", ValidRequestFor(vehicleId));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rentalId = await response.Content.ReadFromJsonAsync<Guid>();

        var expiredReservation = await testWebApplication.GetReservationAsync(expiredReservationId);
        expiredReservation.Status.ShouldBe(ReservationStatus.Expired);
        expiredReservation.CurrentVehicleId.ShouldBeNull();

        var rentalVehicle = await LoadRentalsVehicleAsync(vehicleId);
        rentalVehicle.Reservation.ShouldBeNull();
        rentalVehicle.Rental!.Id.ShouldBe(rentalId);
    }

    private static async Task<Guid> ReserveAsync(HttpClient client, Guid vehicleId, DateTimeOffset startDate)
    {
        var response = await client.PostAsJsonAsync("/reservations", new CreateReservationEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = startDate,
            DurationInSeconds = 3600
        });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>();
    }

    private async Task<RentalsVehicle> LoadRentalsVehicleAsync(Guid vehicleId)
    {
        await using var scope = testWebApplication.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await dbContext.RentalVehicles
            .AsNoTracking()
            .Include(x => x.Rental)
            .Include(x => x.Reservation)
            .SingleAsync(x => x.Id == vehicleId);
    }

    private static CreateRentalEndpoint.Request ValidRequestFor(Guid vehicleId)
    {
        return new CreateRentalEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = DateTimeOffset.Now.AddMinutes(3),
            EndDate = DateTimeOffset.Now.AddDays(1)
        };
    }
}
