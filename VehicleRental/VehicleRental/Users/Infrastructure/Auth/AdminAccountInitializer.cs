using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VehicleRental.Users.Domain;

namespace VehicleRental.Users.Infrastructure.Auth;

public sealed class AdminAccountInitializer(
    IServiceScopeFactory serviceScopeFactory,
    IOptions<AdminAccountOptions> options,
    ILogger<AdminAccountInitializer> logger
) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var email = options.Value.Email;
        var password = options.Value.Password;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("Admin account is not configured, skipping admin account creation");
            return;
        }

        await using var scope = serviceScopeFactory.CreateAsyncScope();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            logger.LogInformation("Admin account {Email} already exists", email);
            return;
        }

        var user = User.CreateNormalUser(email);

        var createResult = await userManager.CreateAsync(user, password);

        if (!createResult.Succeeded)
            throw new InvalidOperationException(
                $"Could not create admin account: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");

        var roleResult = await userManager.AddToRoleAsync(user, UserRole.Admin);

        if (!roleResult.Succeeded)
            throw new InvalidOperationException(
                $"Could not assign admin role: {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");

        logger.LogInformation("Admin account {Email} created", email);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
