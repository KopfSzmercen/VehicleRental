using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using VehicleRental.Users.Endpoints;
using VehicleRental.Vehicles.Endpoints;

namespace VehicleRental.Tests.Integration.Users;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class AdminAccountInitializerTests(TestWebApplication testWebApplication) : IDisposable
{
    private const string AdminEmail = "configured-admin@t.pl";
    private const string AdminPassword = "configuredAdminPassword";

    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenAdminConfigured_Startup_ShouldCreateAdminWhoCanCallAdminEndpoints()
    {
        // Arrange
        await using var application = WithAdminConfigured(AdminPassword);
        var client = application.CreateClient();

        // Act
        var token = await SignInAsync(client, AdminPassword);

        // Assert
        token.ShouldNotBeNull();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PostAsJsonAsync("/vehicles", new CreateVehicleEndpoint.Request
        {
            Name = "Test Car",
            RegistrationNumber = "TEST1234",
            GeoLocalization = new CreateVehicleEndpoint.GeoLocalizationRequest
            {
                Latitude = 40.7128,
                Longitude = -74.0060
            }
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenAdminAlreadyExists_NextStartup_ShouldNotCreateAnotherAccountNorChangePassword()
    {
        // Arrange
        await using var firstStartup = WithAdminConfigured(AdminPassword);
        firstStartup.CreateClient();

        // Act
        await using var secondStartup = WithAdminConfigured("otherAdminPassword");
        var client = secondStartup.CreateClient();

        // Assert
        await testWebApplication.GetUserIdAsync(AdminEmail);

        (await SignInAsync(client, AdminPassword)).ShouldNotBeNull();

        var response = await client.PostAsJsonAsync("users/sign-in", new SignInUserEndpoint.Request
        {
            Email = AdminEmail,
            Password = "otherAdminPassword"
        });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private WebApplicationFactory<Program> WithAdminConfigured(string password)
    {
        return testWebApplication.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Admin:Email", AdminEmail);
            builder.UseSetting("Admin:Password", password);
        });
    }

    private static async Task<string?> SignInAsync(HttpClient client, string password)
    {
        var response = await client.PostAsJsonAsync("users/sign-in", new SignInUserEndpoint.Request
        {
            Email = AdminEmail,
            Password = password
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var result = await response.Content.ReadFromJsonAsync<SignInUserEndpoint.Response>();
        return result?.Token;
    }
}
