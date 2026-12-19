namespace VehicleRental.Users.Infrastructure.Auth;

public sealed class AdminAccountOptions
{
    public const string SectionName = "Admin";

    public string? Email { get; init; }

    public string? Password { get; init; }
}
