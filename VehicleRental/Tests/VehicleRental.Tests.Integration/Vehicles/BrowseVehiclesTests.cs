using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Shouldly;
using VehicleRental.Common.Pagination;
using VehicleRental.Vehicles.Endpoints;

namespace VehicleRental.Tests.Integration.Vehicles;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class BrowseVehiclesTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenValidRequestAndAuthorizedUser_BrowseVehicles_ShouldSucceed()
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
        await client.PostAsJsonAsync("/vehicles", createVehicleRequest);

        // Act
        var response = await client.GetAsync("/vehicles?PageNumber=1&PageSize=10");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var deserializedResponse = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseVehiclesEndpoint.BrowseVehiclesItemDto>>();

        deserializedResponse.ShouldNotBeNull();
        deserializedResponse.ShouldBeOfType<PaginatedEntity<BrowseVehiclesEndpoint.BrowseVehiclesItemDto>>();
    }

    [Theory]
    [InlineData(0, 10, "PageNumber", "Page number must be greater than 0.")]
    [InlineData(1, 0, "PageSize", "Page size must be greater than 0.")]
    [InlineData(-1, 10, "PageNumber", "Page number must be greater than 0.")]
    public async Task GivenPageNumberOrPageSizeBelowOne_BrowseVehicles_ShouldReturnValidationProblem(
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
        var response = await client.GetAsync($"/vehicles?PageNumber={pageNumber}&PageSize={pageSize}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe([expectedErrorKey]);
        problem.Errors[expectedErrorKey].ShouldBe([expectedMessage]);
    }

    [Theory]
    [InlineData(1, 101, "PageSize", "Page size must be at most 100.")]
    [InlineData(1, int.MaxValue, "PageSize", "Page size must be at most 100.")]
    [InlineData(1_000_001, 10, "PageNumber", "Page number must be at most 1000000.")]
    [InlineData(int.MaxValue, 2, "PageNumber", "Page number must be at most 1000000.")]
    [InlineData(65_537, 65_536, "PageSize", "Page size must be at most 100.")]
    public async Task GivenPageNumberOrPageSizeAboveLimit_BrowseVehicles_ShouldReturnValidationProblem(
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
        var response = await client.GetAsync($"/vehicles?PageNumber={pageNumber}&PageSize={pageSize}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe([expectedErrorKey]);
        problem.Errors[expectedErrorKey].ShouldBe([expectedMessage]);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(1_000_000, 10)]
    public async Task GivenPageNumberOrPageSizeAtUpperLimit_BrowseVehicles_ShouldSucceed(int pageNumber, int pageSize)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.GetAsync($"/vehicles?PageNumber={pageNumber}&PageSize={pageSize}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseVehiclesEndpoint.BrowseVehiclesItemDto>>();
        page.ShouldNotBeNull();
        page.PageNumber.ShouldBe(pageNumber);
        page.PageSize.ShouldBe(pageSize);
    }

    [Theory]
    [InlineData("", 1, 10)]
    [InlineData("?PageNumber=2", 2, 10)]
    [InlineData("?PageSize=5", 1, 5)]
    public async Task GivenPagingParametersOmitted_BrowseVehicles_ShouldUseDefaults(
        string query,
        int expectedPageNumber,
        int expectedPageSize)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.GetAsync($"/vehicles{query}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content
            .ReadFromJsonAsync<PaginatedEntity<BrowseVehiclesEndpoint.BrowseVehiclesItemDto>>();
        page.ShouldNotBeNull();
        page.PageNumber.ShouldBe(expectedPageNumber);
        page.PageSize.ShouldBe(expectedPageSize);
    }

    [Theory]
    [InlineData("PageNumber=abc&PageSize=10", "Failed to bind parameter \"int PageNumber\" from \"abc\".")]
    [InlineData("PageNumber=1&PageSize=abc", "Failed to bind parameter \"int PageSize\" from \"abc\".")]
    [InlineData("PageNumber=2147483648&PageSize=10", "Failed to bind parameter \"int PageNumber\" from \"2147483648\".")]
    public async Task GivenUnparseablePagingParameter_BrowseVehicles_ShouldReturnBadRequest(
        string query,
        string expectedMessage)
    {
        // Arrange
        var client = await testWebApplication
            .CreateClient()
            .SignInAsAdminAsync(testWebApplication);

        // Act
        var response = await client.GetAsync($"/vehicles?{query}");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe(expectedMessage);
    }
}