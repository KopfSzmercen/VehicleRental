using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Shouldly;
using VehicleRental.Users.Endpoints;

namespace VehicleRental.Tests.Integration.Users;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class SignInTests(TestWebApplication testWebApplication) : IDisposable, IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await testWebApplication.DisposeAsync();
    }

    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }


    [Fact]
    public async Task GivenUserIsRegistered_SignIn_ShouldSucceed()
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

        // Act
        var response = await client.PostAsJsonAsync("users/sign-in", signInRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var result = await response.Content.ReadFromJsonAsync<SignInUserEndpoint.Response>();

        result.ShouldNotBeNull();
        result.Token.ShouldNotBeNull();

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["token"]);
    }

    [Fact]
    public async Task GivenMissingEmailAndPassword_SignIn_ShouldReturnValidationProblem()
    {
        // Arrange
        var client = testWebApplication.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "users/sign-in",
            new { Email = (string?)null, Password = (string?)null });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.ShouldContainKey("Email");
        problem.Errors.ShouldContainKey("Password");
    }

    [Fact]
    public async Task GivenNoAccountWithEmail_SignIn_ShouldReturnUserNotFound()
    {
        // Arrange
        var client = testWebApplication.CreateClient();

        var signInRequest = new SignInUserEndpoint.Request
        {
            Email = "unknown@t.pl",
            Password = "password"
        };

        // Act
        var response = await client.PostAsJsonAsync("users/sign-in", signInRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("User not found");
    }

    [Fact]
    public async Task GivenWrongPassword_SignIn_ShouldReturnInvalidPasswordWithoutCookie()
    {
        // Arrange
        var client = testWebApplication.CreateClient();

        await client.PostAsJsonAsync("/users", new RegisterUserEndpoint.Request
        {
            Email = "test@t.pl",
            Password = "password"
        });

        var signInRequest = new SignInUserEndpoint.Request
        {
            Email = "test@t.pl",
            Password = "wrongPassword"
        };

        // Act
        var response = await client.PostAsJsonAsync("users/sign-in", signInRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>()).ShouldBe("Invalid password");
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }
}