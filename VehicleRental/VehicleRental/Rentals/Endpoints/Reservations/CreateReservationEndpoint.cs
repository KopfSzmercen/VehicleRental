using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using VehicleRental.Common.Endpoints;
using VehicleRental.Persistence;
using VehicleRental.Rentals.Domain;
using VehicleRental.Rentals.Domain.Reservations;
using VehicleRental.Vehicles;

namespace VehicleRental.Rentals.Endpoints.Reservations;

public sealed class CreateReservationEndpoint : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("", Handle)
            .WithSummary("Create a new reservation for a vehicle")
            .RequireAuthorization()
            .WithRequestValidation<Request>();
    }

    private static async Task<Results<
            Ok<Guid>,
            BadRequest<string>>
    > Handle(
        [FromBody] Request request,
        [FromServices] IRentalsVehicleRepository rentalsRepository,
        [FromServices] ICompletedRentalsRepository completedRentalsRepository,
        [FromServices] IVehiclesModuleApi vehiclesModuleApi,
        [FromServices] IUnitOfWork unitOfWork,
        [FromServices] TimeProvider timeProvider,
        [FromServices] IHttpContextAccessor httpContextAccessor,
        CancellationToken cancellationToken
    )
    {
        var userId = httpContextAccessor.HttpContext?.User.FindFirst("UserId")?.Value!;

        var rentalVehicle = await rentalsRepository.GetByIdAsync(request.VehicleId, cancellationToken);

        if (rentalVehicle is null) return TypedResults.BadRequest("Vehicle not found.");

        var vehicleIsAvailable =
            await vehiclesModuleApi.IsAvailableForRentalAsync(rentalVehicle.Id, cancellationToken);

        var customerId = Guid.Parse(userId);

        var customerHasUnpaidRentals =
            await completedRentalsRepository.HasUnpaidRentalsAsync(customerId, cancellationToken);

        var reservation = Reservation.CreateNew(
            rentalVehicle.Id,
            request.StartDate,
            request.DurationInSeconds,
            timeProvider.GetUtcNow().ToUniversalTime(),
            customerId,
            customerHasUnpaidRentals
        );

        rentalVehicle.Reserve(reservation, vehicleIsAvailable, timeProvider.GetUtcNow().ToUniversalTime());

        await rentalsRepository.UpdateAsync(rentalVehicle, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(reservation.Id);
    }

    internal sealed class CreateReservationEndpointRequestValidator : AbstractValidator<Request>
    {
        public CreateReservationEndpointRequestValidator()
        {
            RuleFor(x => x.VehicleId)
                .NotEmpty().WithMessage("Vehicle ID is required.");

            RuleFor(x => x.StartDate)
                .NotEmpty().WithMessage("Start date is required.")
                .Must(startDate => startDate > DateTimeOffset.UtcNow)
                .WithMessage("Start date must be in the future.")
                .Must(startDate => startDate <= DateTimeOffset.UtcNow.AddDays(StartDateLimit.MaxDaysAhead))
                .WithMessage(StartDateLimit.Message);

            RuleFor(x => x.DurationInSeconds)
                .InclusiveBetween(60, 86400).WithMessage("Duration must be between 60 and 86400 seconds.");
        }
    }

    internal sealed record Request
    {
        public Guid VehicleId { get; init; }
        public DateTimeOffset StartDate { get; init; }
        public int DurationInSeconds { get; init; }
    }
}