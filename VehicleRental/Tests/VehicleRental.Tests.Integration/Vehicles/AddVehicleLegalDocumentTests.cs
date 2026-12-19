using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Shouldly;
using VehicleRental.Vehicles.Endpoints;

namespace VehicleRental.Tests.Integration.Vehicles;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class AddVehicleLegalDocumentTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenValidRequestAndAdminUser_AddLegalDocument_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // First, create a vehicle to add the document to
        var createVehicleRequest = new CreateVehicleEndpoint.Request
        {
            Name = "Test Vehicle for Document",
            RegistrationNumber = "DOC123",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 10,
                Longitude = 10
            }
        };
        var createResponse = await client.PostAsJsonAsync("/vehicles", createVehicleRequest);
        createResponse.EnsureSuccessStatusCode();
        var vehicleId = await createResponse.Content.ReadFromJsonAsync<Guid>();

        var addDocumentRequest = new AddVehicleLegalDocumentEndpoint.Request
        {
            Name = "Insurance Policy",
            ValidTo = DateTimeOffset.UtcNow.AddYears(1)
        };

        // Act
        var response = await client.PostAsJsonAsync($"/vehicles/{vehicleId}/legal-documents", addDocumentRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var documentId = await response.Content.ReadFromJsonAsync<Guid>();
        documentId.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task GivenInvalidVehicleId_AddLegalDocument_ShouldReturnNotFound()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var invalidVehicleId = Guid.NewGuid();
        var addDocumentRequest = new AddVehicleLegalDocumentEndpoint.Request
        {
            Name = "Insurance Policy",
            ValidTo = DateTimeOffset.UtcNow.AddYears(1)
        };

        // Act
        var response =
            await client.PostAsJsonAsync($"/vehicles/{invalidVehicleId}/legal-documents", addDocumentRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Vehicle not found.");
    }

    [Fact]
    public async Task GivenEmptyNameAndPastValidTo_AddLegalDocument_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedVehicleInVerificationAsync();

        var addDocumentRequest = new AddVehicleLegalDocumentEndpoint.Request
        {
            Name = " ",
            ValidTo = DateTimeOffset.UtcNow.AddDays(-1)
        };

        // Act
        var response = await client.PostAsJsonAsync($"/vehicles/{vehicleId}/legal-documents", addDocumentRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["Name", "ValidTo"], ignoreOrder: true);
        problem.Errors["Name"].ShouldBe(["Document name cannot be empty."]);
        problem.Errors["ValidTo"].ShouldBe(["ValidTo date must be in the future."]);
    }

    [Fact]
    public async Task GivenNameTooLong_AddLegalDocument_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedVehicleInVerificationAsync();

        var addDocumentRequest = new AddVehicleLegalDocumentEndpoint.Request
        {
            Name = new string('D', 201),
            ValidTo = DateTimeOffset.UtcNow.AddDays(30)
        };

        // Act
        var response = await client.PostAsJsonAsync($"/vehicles/{vehicleId}/legal-documents", addDocumentRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["Name"]);
        problem.Errors["Name"].ShouldBe(["Document name cannot be longer than 200 characters."]);
    }

    [Fact]
    public async Task GivenNameOfMaximumLength_AddLegalDocument_ShouldSucceed()
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        var vehicleId = await testWebApplication.SeedVehicleInVerificationAsync();

        var addDocumentRequest = new AddVehicleLegalDocumentEndpoint.Request
        {
            Name = new string('D', 200),
            ValidTo = DateTimeOffset.UtcNow.AddDays(30)
        };

        // Act
        var response = await client.PostAsJsonAsync($"/vehicles/{vehicleId}/legal-documents", addDocumentRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}