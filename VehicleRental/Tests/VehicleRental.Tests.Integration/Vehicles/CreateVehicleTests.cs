using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Shouldly;
using VehicleRental.Vehicles.Endpoints;

namespace VehicleRental.Tests.Integration.Vehicles;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class CreateVehicleTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenValidRequestAndAdminUser_CreateVehicle_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = "Test Car",
            RegistrationNumber = "TEST1234",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 40.7128,
                Longitude = -74.0060
            }
        };

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", createVehicleRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var vehicleId = await response.Content.ReadFromJsonAsync<Guid>();
        vehicleId.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task GivenRegistrationNumberAlreadyUsed_CreateVehicle_ShouldReturnBadRequest()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = "Test Car",
            RegistrationNumber = "TEST1234",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 10,
                Longitude = 10
            }
        };

        (await client.PostAsJsonAsync("/vehicles", createVehicleRequest)).EnsureSuccessStatusCode();

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", createVehicleRequest with { Name = "Other Car" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>())
            .ShouldBe("Vehicle with registration number TEST1234 already exists.");
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(-90.5, 0)]
    [InlineData(0, 180.5)]
    [InlineData(0, -200)]
    public async Task GivenCoordinatesOutOfRange_CreateVehicle_ShouldReturnValidationProblem(
        double latitude,
        double longitude)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = "Test Car",
            RegistrationNumber = "TEST1234",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = latitude,
                Longitude = longitude
            }
        };

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", createVehicleRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task GivenEmptyNameAndRegistrationNumber_CreateVehicle_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = " ",
            RegistrationNumber = "",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 10,
                Longitude = 10
            }
        };

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", createVehicleRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.ShouldContainKey("Name");
        problem.Errors.ShouldContainKey("RegistrationNumber");
    }

    [Fact]
    public async Task GivenMissingGeoLocalization_CreateVehicle_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.PostAsJsonAsync(
            "/vehicles",
            new { Name = "Test Car", RegistrationNumber = "TEST1234" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.ShouldContainKey("GeoLocalization");
    }

    [Theory]
    [InlineData(201, 8, "Name")]
    [InlineData(8, 51, "RegistrationNumber")]
    public async Task GivenNameOrRegistrationNumberTooLong_CreateVehicle_ShouldReturnValidationProblem(
        int nameLength,
        int registrationNumberLength,
        string expectedErrorKey)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = new string('N', nameLength),
            RegistrationNumber = new string('R', registrationNumberLength),
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 10,
                Longitude = 10
            }
        };

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", createVehicleRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe([expectedErrorKey]);
    }

    [Fact]
    public async Task GivenNameAndRegistrationNumberOfMaximumLength_CreateVehicle_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = new string('N', 200),
            RegistrationNumber = new string('R', 50),
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 10,
                Longitude = 10
            }
        };

        // Act
        var response = await client.PostAsJsonAsync("/vehicles", createVehicleRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}