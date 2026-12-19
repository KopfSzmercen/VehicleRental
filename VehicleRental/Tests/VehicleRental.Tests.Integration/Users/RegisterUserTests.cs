using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Shouldly;
using VehicleRental.Users.Endpoints;

namespace VehicleRental.Tests.Integration.Users;

[Collection(nameof(IntegrationTestsCollectionFixture))]
public class RegisterUserTests(TestWebApplication testWebApplication) : IDisposable
{
    private readonly HttpClient _client = testWebApplication.CreateClient();

    public void Dispose()
    {
        testWebApplication.ResetDatabaseAsync().Wait();
    }

    [Fact]
    public async Task GivenEmailIsUnique_RegisterUser_ShouldSucceed()
    {
        // Arrange
        var registerUserRequest = new RegisterUserEndpoint.Request
        {
            Email = "email@t.pl",
            Password = "password"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/users", registerUserRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GivenEmailIsNotUnique_RegisterUser_ShouldFail()
    {
        // Arrange
        var registerUserRequest = new RegisterUserEndpoint.Request
        {
            Email = "email@t.pl",
            Password = "password"
        };

        await _client.PostAsJsonAsync("/users", registerUserRequest);

        // Act
        var response = await _client.PostAsJsonAsync("/users", registerUserRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<string>())
            .ShouldBe("Username 'email@t.pl' is already taken.");
    }

    [Fact]
    public async Task GivenEmailLongerThan256Characters_RegisterUser_ShouldReturnValidationProblem()
    {
        // Arrange
        var registerUserRequest = new RegisterUserEndpoint.Request
        {
            Email = new string('a', 252) + "@t.pl",
            Password = "password"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/users", registerUserRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["Email"]);
        problem.Errors["Email"].ShouldBe(["Email cannot be longer than 256 characters."]);
    }

    [Fact]
    public async Task GivenEmailOf256Characters_RegisterUser_ShouldSucceed()
    {
        // Arrange
        var registerUserRequest = new RegisterUserEndpoint.Request
        {
            Email = new string('a', 251) + "@t.pl",
            Password = "password"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/users", registerUserRequest);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}