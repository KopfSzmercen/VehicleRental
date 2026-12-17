using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Shouldly;
using VehicleRental.Users.Infrastructure.Tokens;

namespace VehicleTests.Tests.Unit.Users.Infrastructure.Tokens;

public class TokensManagerTests
{
    [Fact]
    public void ItShouldGenerateJwt()
    {
        //Arrange
        var tokensOptions = new TokensOptions
        {
            Audience = "Audience",
            Issuer = "Issuer",
            Secret = "12345678901234567890abcdefghijklmnopqu"
        };

        var sut = new TokensManager(Options.Create(tokensOptions));

        //Act
        var userId = Guid.NewGuid();

        var token = sut.CreateToken(userId, ["Admin", "User"]);

        //Assert
        token.ShouldNotBeNull();
        token.AccessToken.ShouldNotBeNullOrEmpty();

        var handler = new JwtSecurityTokenHandler();
        var jwtToken = handler.ReadJwtToken(token.AccessToken);
        jwtToken.ShouldNotBeNull();

        var claims = jwtToken.Claims.ToList();
        claims.ShouldNotBeNull();
        claims.ShouldContain(c => c.Type == ClaimTypes.Role && c.Value == "Admin");
        claims.ShouldContain(c => c.Type == ClaimTypes.Role && c.Value == "User");
        claims.ShouldContain(c => c.Type == "sub" && c.Value == userId.ToString());
        claims.ShouldContain(c => c.Type == "UserId" && c.Value == userId.ToString());

        claims.Select(c => c.Type).Distinct().OrderBy(t => t).ShouldBe(
            new[] { "aud", "exp", "iat", "iss", "jti", "nbf", "sub", "UserId", ClaimTypes.Role }.OrderBy(t => t));

        (jwtToken.ValidTo - jwtToken.ValidFrom).ShouldBe(TimeSpan.FromMinutes(30));
    }
}