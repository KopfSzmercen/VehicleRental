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
    [InlineData(100, 0, "GeoLocalization.Latitude", "Latitude must be between -90 and 90 degrees.")]
    [InlineData(-90.5, 0, "GeoLocalization.Latitude", "Latitude must be between -90 and 90 degrees.")]
    [InlineData(0, 180.5, "GeoLocalization.Longitude", "Longitude must be between -180 and 180 degrees.")]
    [InlineData(0, -200, "GeoLocalization.Longitude", "Longitude must be between -180 and 180 degrees.")]
    public async Task GivenCoordinatesOutOfRange_CreateVehicle_ShouldReturnValidationProblem(
        double latitude,
        double longitude,
        string expectedErrorKey,
        string expectedMessage)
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
        problem.Errors.Keys.ShouldBe([expectedErrorKey]);
        problem.Errors[expectedErrorKey].ShouldBe([expectedMessage]);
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
        problem.Errors.Keys.ShouldBe(["Name", "RegistrationNumber"], ignoreOrder: true);
        problem.Errors["Name"].ShouldBe(["Name cannot be empty."]);
        problem.Errors["RegistrationNumber"].ShouldBe(["Registration number cannot be empty."]);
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
        problem.Errors.Keys.ShouldBe(["GeoLocalization"]);
        problem.Errors["GeoLocalization"].ShouldBe(["GeoLocalization is required."]);
    }

    [Theory]
    [InlineData(201, 8, "Name", "Name cannot be longer than 200 characters.")]
    [InlineData(8, 51, "RegistrationNumber", "Registration number cannot be longer than 50 characters.")]
    public async Task GivenNameOrRegistrationNumberTooLong_CreateVehicle_ShouldReturnValidationProblem(
        int nameLength,
        int registrationNumberLength,
        string expectedErrorKey,
        string expectedMessage)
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
        problem.Errors[expectedErrorKey].ShouldBe([expectedMessage]);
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