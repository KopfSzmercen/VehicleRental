using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using VehicleRental.Common.Pagination;
using VehicleRental.Persistence;
using VehicleRental.Rentals.Domain;
using VehicleRental.Rentals.Domain.Payments;
using VehicleRental.Rentals.Endpoints;
using VehicleRental.Users.Domain;
using VehicleRental.Vehicles.Domain;
using VehicleRental.Vehicles.Domain.Vehicles;

namespace VehicleRental.Tests.Integration.Rentals;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class BrowsingRentalsTests(TestWebApplication testWebApplication) : IDisposable
{
    void IDisposable.Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenUserIsNormalUser_BrowseRentals_ShouldReturn_OnlyCurrentUserRentals()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsUserAsync(testWebApplication);

        Guid rentalId;
        Guid userId;
        using (var scope = testWebApplication.Services.CreateScope())
        {
            var scopedServices = scope.ServiceProvider;
            var dbContext = scopedServices.GetRequiredService<AppDbContext>();
            var userManager = scopedServices.GetRequiredService<UserManager<User>>();

            var user = await dbContext.Users.FirstAsync();
            userId = user.Id;

            var vehicle = Vehicle.CreateNew(
                "Test Car",
                "TEST1234",
                GeoLocalization.Create(40.7128, -74.0060),
                true,
                DateTimeOffset.UtcNow
            );

            var vehicle2 = Vehicle.CreateNew(
                "Test Car 2",
                "TEST5678",
                GeoLocalization.Create(40.7128, -74.0060),
                true,
                DateTimeOffset.UtcNow
            );

            await dbContext.Vehicles.AddRangeAsync(vehicle, vehicle2);

            var startDate = DateTimeOffset.UtcNow.AddDays(1);
            var rental = Rental.CreateNew(
                vehicle.Id,
                user.Id,
                startDate,
                startDate.AddHours(2),
                new Money(1000, Currency.USD),
                customerHasUnpaidRentals: false,
                DateTimeOffset.Now
            );
            rentalId = rental.Id;

            var otherUser = User.CreateNormalUser("otherUser@t.pl");

            await userManager.CreateAsync(otherUser, "userSecurePassword123");

            await userManager.AddToRoleAsync(otherUser, UserRole.User);

            var createdOtherUser = await userManager.FindByEmailAsync("otherUser@t.pl");

            var rentalOfOtherUser = Rental.CreateNew(
                vehicle2.Id,
                createdOtherUser!.Id,
                DateTimeOffset.UtcNow.AddDays(1),
                DateTimeOffset.UtcNow.AddDays(2),
                new Money(1000, Currency.USD),
                customerHasUnpaidRentals: false,
                DateTimeOffset.Now
            );

            var rentalVehicle = RentalsVehicle.CreateNew(
                vehicle.Id,
                DateTimeOffset.Now
            );

            rentalVehicle.Rent(rental, true, DateTimeOffset.Now);

            var rentalVehicleOfOtherUser = RentalsVehicle.CreateNew(
                vehicle2.Id,
                DateTimeOffset.Now
            );

            rentalVehicleOfOtherUser.Rent(rentalOfOtherUser, true, DateTimeOffset.Now);

            await dbContext.RentalVehicles.AddRangeAsync(rentalVehicle, rentalVehicleOfOtherUser);

            await dbContext.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync("/rentals?PageNumber=1&PageSize=10");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rentals = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseRentalsEndpoint.BrowseRentalItemResponse>>();

        rentals.ShouldNotBeNull();
        rentals.Items.Count().ShouldBe(1);
        rentals.Items.First().UserId.ShouldBe(userId);
        rentals.Items.First().Id.ShouldBe(rentalId);
        rentals.Items.First().PriceAmount.ShouldBe(20);
        rentals.Items.First().PriceCurrency.ShouldBe("USD");
    }

    [Fact]
    public async Task GivenUserIsAdmin_BrowseRentals_ShouldReturn_AllRentals()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        using (var scope = testWebApplication.Services.CreateScope())
        {
            var scopedServices = scope.ServiceProvider;
            var dbContext = scopedServices.GetRequiredService<AppDbContext>();
            var userManager = scopedServices.GetRequiredService<UserManager<User>>();

            var otherUser = User.CreateNormalUser("normalUser@t.pl");
            await userManager.CreateAsync(otherUser, "userSecurePassword123");
            await userManager.AddToRoleAsync(otherUser, UserRole.User);
            var createdOtherUser = await userManager.FindByEmailAsync("normalUser@t.pl");

            var vehicle = Vehicle.CreateNew(
                "Test Car",
                "TEST1234",
                GeoLocalization.Create(40.7128, -74.0060),
                true,
                DateTimeOffset.UtcNow
            );

            var vehicle2 = Vehicle.CreateNew(
                "Test Car 2",
                "TEST5678",
                GeoLocalization.Create(40.7128, -74.0060),
                true,
                DateTimeOffset.UtcNow
            );

            await dbContext.Vehicles.AddRangeAsync(vehicle, vehicle2);

            var vehicleRental = RentalsVehicle.CreateNew(
                vehicle.Id,
                DateTimeOffset.Now
            );

            var startDate = DateTimeOffset.UtcNow.AddDays(1);
            var rental = Rental.CreateNew(
                vehicle.Id,
                createdOtherUser!.Id,
                startDate,
                startDate.AddHours(3),
                new Money(1000, Currency.USD),
                customerHasUnpaidRentals: false,
                DateTimeOffset.Now
            );

            vehicleRental.Rent(rental, true, DateTimeOffset.Now);

            dbContext.RentalVehicles.Add(vehicleRental);

            await dbContext.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync("/rentals?PageNumber=1&PageSize=10");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rentals = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseRentalsEndpoint.BrowseRentalItemResponse>>();

        rentals.ShouldNotBeNull();
        rentals.Items.Count().ShouldBe(1);
        rentals.Items.First().PriceAmount.ShouldBe(30);
        rentals.Items.First().PriceCurrency.ShouldBe("USD");
    }

    [Fact]
    public async Task BrowseRentals_ShouldReturnPaymentStatus_ToTheCustomerAndTheAdministrator()
    {
        // Arrange
        var customer = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var admin = await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);

        var paidRentalId = await CreateRentalAsync(customer, await testWebApplication.SeedAvailableVehicleAsync());
        var unpaidRentalId = await CreateRentalAsync(customer, await testWebApplication.SeedAvailableVehicleAsync());
        var activeRentalId = await CreateRentalAsync(customer, await testWebApplication.SeedAvailableVehicleAsync());

        (await customer.PutAsJsonAsync($"/rentals/{paidRentalId}/finish", new object())).EnsureSuccessStatusCode();

        testWebApplication.PaymentGateway.ChargeResult = ChargeResult.Declined;
        (await customer.PutAsJsonAsync($"/rentals/{unpaidRentalId}/finish", new object())).EnsureSuccessStatusCode();

        foreach (var client in new[] { customer, admin })
        {
            // Act
            var response = await client.GetAsync("/rentals?PageNumber=1&PageSize=10");

            // Assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var rentals = (await response.Content
                .ReadFromJsonAsync<PaginatedEntity<BrowseRentalsEndpoint.BrowseRentalItemResponse>>())!
                .Items.ToDictionary(r => r.Id);

            rentals[paidRentalId].PaymentStatus.ShouldBe(PaymentStatus.Paid);
            rentals[paidRentalId].PaidAt.ShouldNotBeNull();

            rentals[unpaidRentalId].PaymentStatus.ShouldBe(PaymentStatus.Unpaid);
            rentals[unpaidRentalId].PaidAt.ShouldBeNull();

            rentals[activeRentalId].PaymentStatus.ShouldBeNull();
            rentals[activeRentalId].PaidAt.ShouldBeNull();
        }

        // The status travels as its name, not as a number.
        var json = await customer.GetStringAsync("/rentals?PageNumber=1&PageSize=10");
        json.ShouldContain("\"paymentStatus\":\"Unpaid\"");
    }

    private static async Task<Guid> CreateRentalAsync(HttpClient client, Guid vehicleId)
    {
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

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(-1, 10)]
    public async Task GivenPageNumberOrPageSizeBelowOne_BrowseRentals_ShouldReturnValidationProblem(
        int pageNumber,
        int pageSize)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.GetAsync($"/rentals?PageNumber={pageNumber}&PageSize={pageSize}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.ShouldNotBeEmpty();
    }
}