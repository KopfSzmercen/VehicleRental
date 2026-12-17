using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using VehicleRental.Persistence;
using VehicleRental.Users.Endpoints;

namespace VehicleRental.Tests.Integration.Users;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class GetMeTests(TestWebApplication testWebApplication) : IDisposable
{
    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenUserIsSignedIn_GetMe_ShouldSucceed()
    {
        // Arrange
        var client = testWebApplication.CreateClient();
        var registerUserRequest = new RegisterUserEndpoint.Request
        {
            Email = "test@t.pl",
            Password = "password"
        };

        await client.PostAsJsonAsync("/users", registerUserRequest);

        var signInRequest = new SignInUserEndpoint.Request
        {
            Email = "test@t.pl",
            Password = "password"
        };

        var signInResponse = await client.PostAsJsonAsync("users/sign-in", signInRequest);
        var signInResult = await signInResponse.Content.ReadFromJsonAsync<SignInUserEndpoint.Response>();

        // Act
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", signInResult!.Token);
        var response = await client.GetAsync("users/me");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenUserIsSignedInWithCookieOnly_GetMe_ShouldReturnCurrentUser()
    {
        // Arrange
        var client = testWebApplication.CreateClient();
        var registerUserRequest = new RegisterUserEndpoint.Request
        {
            Email = "cookie@t.pl",
            Password = "password"
        };

        await client.PostAsJsonAsync("/users", registerUserRequest);

        var signInRequest = new SignInUserEndpoint.Request
        {
            Email = "cookie@t.pl",
            Password = "password"
        };

        var signInResponse = await client.PostAsJsonAsync("users/sign-in", signInRequest);
        signInResponse.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBeTrue();
        cookies!.ShouldContain(c => c.StartsWith("VehicleRentalIntegrationTests-auth="));

        // Act
        client.DefaultRequestHeaders.Authorization.ShouldBeNull();
        var response = await client.GetAsync("users/me");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var me = await response.Content.ReadFromJsonAsync<GetMeEndpoint.Response>();
        me.ShouldNotBeNull();
        me.Email.ShouldBe("cookie@t.pl");

        using var scope = testWebApplication.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await dbContext.UserClaims.CountAsync()).ShouldBe(0);
    }
}