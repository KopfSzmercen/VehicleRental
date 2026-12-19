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
using VehicleRental.Rentals.Domain.Reservations;
using VehicleRental.Rentals.Endpoints.Reservations;
using VehicleRental.Users.Domain;

namespace VehicleRental.Tests.Integration.Reservations;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class BrowsingReservationsTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenUserIsNormalUser_BrowseReservations_ShouldReturn_OnlyCurrentUserReservations()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsUserAsync(testWebApplication);

        Guid currentUserReservationVehicleId;
        Guid currentUserId;
        using (var scope = testWebApplication.Services.CreateScope())
        {
            var scopedServices = scope.ServiceProvider;
            var dbContext = scopedServices.GetRequiredService<AppDbContext>();
            var userManager = scopedServices.GetRequiredService<UserManager<User>>();

            var currentUser = await dbContext.Users.FirstAsync();
            currentUserId = currentUser.Id;

            // Create vehicles for reservations
            var vehicle1 = RentalsVehicle.CreateNew(Guid.NewGuid(), DateTimeOffset.UtcNow);
            var vehicle2 = RentalsVehicle.CreateNew(Guid.NewGuid(), DateTimeOffset.UtcNow);

            await dbContext.RentalVehicles.AddRangeAsync(vehicle1, vehicle2);

            // Create another user
            var otherUser = User.CreateNormalUser("otherUser@test.com");
            await userManager.CreateAsync(otherUser, "userSecurePassword123");
            await userManager.AddToRoleAsync(otherUser, UserRole.User);
            var createdOtherUser = await userManager.FindByEmailAsync("otherUser@test.com");

            // Create reservation for current user
            var currentUserReservation = Reservation.CreateNew(
                vehicle1.Id,
                DateTimeOffset.UtcNow.AddDays(1),
                new ReservationDurationInSeconds(3600),
                DateTimeOffset.UtcNow,
                currentUserId,
                customerHasUnpaidRentals: false
            );
            currentUserReservationVehicleId = vehicle1.Id;

            // Create reservation for other user
            var otherUserReservation = Reservation.CreateNew(
                vehicle2.Id,
                DateTimeOffset.UtcNow.AddDays(1),
                new ReservationDurationInSeconds(3600),
                DateTimeOffset.UtcNow,
                createdOtherUser!.Id,
                customerHasUnpaidRentals: false
            );

            vehicle1.Reserve(currentUserReservation, true, DateTimeOffset.UtcNow);
            vehicle2.Reserve(otherUserReservation, true, DateTimeOffset.UtcNow);

            await dbContext.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync("/reservations?PageNumber=1&PageSize=10");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var result = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseReservationsEndpoint.BrowseReservationItemResponse>>();

        // Assert
        result.ShouldNotBeNull();
        result.Items.Count().ShouldBe(1);
        result.Items.First().UserId.ShouldBe(currentUserId);
        result.Items.First().VehicleId.ShouldBe(currentUserReservationVehicleId);
    }

    [Fact]
    public async Task GivenUserIsAdmin_BrowseReservations_ShouldReturn_ReservationsOfAllUsers()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        Guid someUserReservationVehicleId;
        using (var scope = testWebApplication.Services.CreateScope())
        {
            var scopedServices = scope.ServiceProvider;
            var dbContext = scopedServices.GetRequiredService<AppDbContext>();
            var userManager = scopedServices.GetRequiredService<UserManager<User>>();

            // Create vehicles for reservations
            var vehicle1 = RentalsVehicle.CreateNew(Guid.NewGuid(), DateTimeOffset.UtcNow);
            var vehicle2 = RentalsVehicle.CreateNew(Guid.NewGuid(), DateTimeOffset.UtcNow);

            await dbContext.RentalVehicles.AddRangeAsync(vehicle1, vehicle2);

            // Create current user
            var user = User.CreateNormalUser("test@t.com");
            await userManager.CreateAsync(user, "userSecurePassword123");
            await userManager.AddToRoleAsync(user, UserRole.User);
            var createdUser = await userManager.FindByEmailAsync("test@t.com");
            var userId = createdUser!.Id;

            // Create reservation for current user
            var userReservation = Reservation.CreateNew(
                vehicle1.Id,
                DateTimeOffset.UtcNow.AddDays(1),
                new ReservationDurationInSeconds(3600),
                DateTimeOffset.UtcNow,
                userId,
                customerHasUnpaidRentals: false
            );

            someUserReservationVehicleId = userReservation.VehicleId;
            vehicle1.Reserve(userReservation, true, DateTimeOffset.UtcNow);
            await dbContext.SaveChangesAsync();
        }

        // Act
        var response = await client.GetAsync("/reservations?PageNumber=1&PageSize=10");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseReservationsEndpoint.BrowseReservationItemResponse>>();

        // Assert
        result.ShouldNotBeNull();
        result.Items.Count().ShouldBe(1);
        result.Items.First().UserId.ShouldNotBe(Guid.Empty);
        result.Items.First().VehicleId.ShouldBe(someUserReservationVehicleId);
        result.Items.First().Status.ShouldBe(ReservationStatus.Active);
    }

    [Fact]
    public async Task GivenStoredActiveReservationWhoseWindowHasPassed_BrowseReservations_ShouldShowItAsExpired()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsUserAsync(testWebApplication);

        var userId = await testWebApplication.GetUserIdAsync("user@t.pl");
        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var reservationId = await testWebApplication.SeedExpiredReservationAsync(vehicleId, userId);

        // Act
        var response = await client.GetAsync("/reservations?PageNumber=1&PageSize=10");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseReservationsEndpoint.BrowseReservationItemResponse>>();

        result.ShouldNotBeNull();
        var item = result.Items.Single();
        item.Id.ShouldBe(reservationId);
        item.Status.ShouldBe(ReservationStatus.Expired);

        // Browsing doesn't write: the stored row is still Active until the vehicle is used.
        (await testWebApplication.GetReservationAsync(reservationId)).Status.ShouldBe(ReservationStatus.Active);
    }

    [Fact]
    public async Task GivenCancelledReservation_BrowseReservations_ShouldShowItAsCancelled()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsUserAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedAvailableVehicleAsync();
        var createResponse = await client.PostAsJsonAsync("/reservations", new CreateReservationEndpoint.Request
        {
            VehicleId = vehicleId,
            StartDate = DateTimeOffset.UtcNow.AddMinutes(3),
            DurationInSeconds = 3600
        });
        createResponse.EnsureSuccessStatusCode();
        var reservationId = await createResponse.Content.ReadFromJsonAsync<Guid>();
        (await client.PutAsync($"/reservations/{reservationId}/cancel", null)).EnsureSuccessStatusCode();

        // Act
        var response = await client.GetAsync("/reservations?PageNumber=1&PageSize=10");

        // Assert
        var result = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseReservationsEndpoint.BrowseReservationItemResponse>>();

        result.ShouldNotBeNull();
        result.Items.Single().Status.ShouldBe(ReservationStatus.Cancelled);
    }

    [Fact]
    public async Task GivenUserFiltersByVehicles_BrowseReservations_ShouldReturnOwnReservationsOfThoseVehiclesAndIgnoreUsersFilter()
    {
        // Arrange
        var (user, _, vehicleA, _, _) = await ReserveThreeVehiclesAsync();
        var adminId = await testWebApplication.GetUserIdAsync("admin@admin.com");

        // Act
        var items = await BrowseAsync(user, $"VehiclesIds={vehicleA}&UsersIds={adminId}");

        // Assert
        var item = items.ShouldHaveSingleItem();
        item.VehicleId.ShouldBe(vehicleA);
        item.UserId.ShouldBe(await testWebApplication.GetUserIdAsync("user@t.pl"));
    }

    [Fact]
    public async Task GivenAdminFiltersByUsersOrVehicles_BrowseReservations_ShouldNarrowTheResults()
    {
        // Arrange
        var (_, admin, vehicleA, vehicleB, vehicleC) = await ReserveThreeVehiclesAsync();
        var userId = await testWebApplication.GetUserIdAsync("user@t.pl");

        // Act
        var byUser = await BrowseAsync(admin, $"UsersIds={userId}");
        var byVehicle = await BrowseAsync(admin, $"VehiclesIds={vehicleC}");
        var byUserAndVehicle = await BrowseAsync(admin, $"UsersIds={userId}&VehiclesIds={vehicleB}&VehiclesIds={vehicleC}");

        // Assert
        byUser.Select(i => i.VehicleId).ShouldBe([vehicleA, vehicleB], ignoreOrder: true);
        byUser.ShouldAllBe(i => i.UserId == userId);

        byVehicle.ShouldHaveSingleItem().UserId.ShouldNotBe(userId);

        byUserAndVehicle.ShouldHaveSingleItem().VehicleId.ShouldBe(vehicleB);
    }

    // The user ("user@t.pl") reserves vehicles A and B, the administrator ("admin@admin.com") reserves vehicle C.
    private async Task<(HttpClient User, HttpClient Admin, Guid VehicleA, Guid VehicleB, Guid VehicleC)>
        ReserveThreeVehiclesAsync()
    {
        var user = await testWebApplication.CreateClient().SignInAsUserAsync(testWebApplication);
        var admin = await testWebApplication.CreateClient().SignInAsAdminAsync(testWebApplication);

        var vehicleA = await testWebApplication.SeedAvailableVehicleAsync();
        var vehicleB = await testWebApplication.SeedAvailableVehicleAsync();
        var vehicleC = await testWebApplication.SeedAvailableVehicleAsync();

        foreach (var (client, vehicleId) in new[] { (user, vehicleA), (user, vehicleB), (admin, vehicleC) })
        {
            var response = await client.PostAsJsonAsync("/reservations", new CreateReservationEndpoint.Request
            {
                VehicleId = vehicleId,
                StartDate = DateTimeOffset.UtcNow.AddMinutes(3),
                DurationInSeconds = 3600
            });
            response.EnsureSuccessStatusCode();
        }

        return (user, admin, vehicleA, vehicleB, vehicleC);
    }

    private static async Task<List<BrowseReservationsEndpoint.BrowseReservationItemResponse>> BrowseAsync(
        HttpClient client,
        string filters)
    {
        var response = await client.GetAsync($"/reservations?PageNumber=1&PageSize=10&{filters}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var result = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseReservationsEndpoint.BrowseReservationItemResponse>>();

        return result!.Items.ToList();
    }

    [Theory]
    [InlineData(0, 10, "PageNumber", "Page number must be greater than 0.")]
    [InlineData(1, 0, "PageSize", "Page size must be greater than 0.")]
    [InlineData(-1, 10, "PageNumber", "Page number must be greater than 0.")]
    public async Task GivenPageNumberOrPageSizeBelowOne_BrowseReservations_ShouldReturnValidationProblem(
        int pageNumber,
        int pageSize,
        string expectedErrorKey,
        string expectedMessage)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.GetAsync($"/reservations?PageNumber={pageNumber}&PageSize={pageSize}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe([expectedErrorKey]);
        problem.Errors[expectedErrorKey].ShouldBe([expectedMessage]);
    }

    [Fact]
    public async Task GivenPagingParametersOmitted_BrowseReservations_ShouldUseFirstPageOfTen()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.GetAsync("/reservations");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseReservationsEndpoint.BrowseReservationItemResponse>>();
        page.ShouldNotBeNull();
        page.PageNumber.ShouldBe(1);
        page.PageSize.ShouldBe(10);
    }
}