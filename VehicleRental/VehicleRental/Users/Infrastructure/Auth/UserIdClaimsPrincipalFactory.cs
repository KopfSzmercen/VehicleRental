using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VehicleRental.Users.Domain;

namespace VehicleRental.Users.Infrastructure.Auth;

internal sealed class UserIdClaimsPrincipalFactory(
    UserManager<User> userManager,
    RoleManager<UserRole> roleManager,
    IOptions<IdentityOptions> options
) : UserClaimsPrincipalFactory<User, UserRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(User user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        identity.AddClaim(new Claim("UserId", user.Id.ToString()));

        return identity;
    }
}
