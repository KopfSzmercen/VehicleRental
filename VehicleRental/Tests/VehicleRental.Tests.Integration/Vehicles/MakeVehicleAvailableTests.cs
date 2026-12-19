using System.Net;
using System.Net.Http.Json;
using Shouldly;
using VehicleRental.Vehicles.Endpoints;

namespace VehicleRental.Tests.Integration.Vehicles;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class MakeVehicleAvailableTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenValidRequestAndAdminUser_MakeVehicleAvailable_ShouldSucceedAndReturnOk()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = "Test Vehicle To Make Available",
            RegistrationNumber = "AVAIL123",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 50.0,
                Longitude = 19.0
            }
        };

        var createResponse = await client.PostAsJsonAsync(VehiclesEndpointsExtensions.BaseUrl, createVehicleRequest);
        var vehicleId = await createResponse.Content.ReadFromJsonAsync<Guid>();


        var addDocumentRequest = new AddVehicleLegalDocumentEndpoint.Request
        {
            Name = "Insurance",
            ValidTo = DateTimeOffset.UtcNow.AddYears(1)
        };

        await client.PostAsJsonAsync($"{VehiclesEndpointsExtensions.BaseUrl}/{vehicleId}/legal-documents",
            addDocumentRequest);

        // Act
        var makeAvailableResponse =
            await client.PutAsync($"{VehiclesEndpointsExtensions.BaseUrl}/{vehicleId}/make-available", null);

        // Assert
        makeAvailableResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenUnknownVehicle_MakeVehicleAvailable_ShouldReturnNotFound()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response =
            await client.PutAsync($"{VehiclesEndpointsExtensions.BaseUrl}/{Guid.NewGuid()}/make-available", null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle not found.");
    }

    [Fact]
    public async Task GivenVehicleWithoutLegalDocument_MakeVehicleAvailable_ShouldReturnBadRequest()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedVehicleInVerificationAsync();

        // Act
        var response =
            await client.PutAsync($"{VehiclesEndpointsExtensions.BaseUrl}/{vehicleId}/make-available", null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>())
            .ShouldBe("To make available vehicle must have at least one legal document.");
    }
}