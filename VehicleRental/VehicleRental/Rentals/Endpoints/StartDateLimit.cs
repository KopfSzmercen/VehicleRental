namespace VehicleRental.Rentals.Endpoints;

// Upper bound on the start date of a new reservation or rental, shared by both request validators.
internal static class StartDateLimit
{
    public const int MaxDaysAhead = 7;

    public const string Message = "Start date must be at most 7 days in the future.";
}
