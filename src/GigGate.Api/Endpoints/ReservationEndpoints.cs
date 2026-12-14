using GigGate.Api.Application;

namespace GigGate.Api.Endpoints;

public sealed record CreateReservationRequest(Guid TierId, int Quantity);

/// <summary>HTTP boundary for the ten-minute inventory hold (UC-007).</summary>
public static class ReservationEndpoints
{
    public static void MapReservations(this IEndpointRouteBuilder routes)
    {
        var secured = routes.MapGroup("/api/v1").RequireAuthorization();

        secured.MapPost("/events/{eventId:guid}/reservations", async (
            Guid eventId,
            CreateReservationRequest request,
            HttpContext http,
            ReservationService reservations,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            var result = await reservations.ReserveAsync(
                eventId, request.TierId, http.User.UserId(), request.Quantity, clock.GetUtcNow(), ct);

            if (!result.Ok)
            {
                var (status, title, detail) = result.Error switch
                {
                    ReserveError.EventNotFound => (StatusCodes.Status404NotFound, "Event not found", "The event is not published or does not exist."),
                    ReserveError.SalesClosed => (StatusCodes.Status409Conflict, "Sales are closed", "Tickets cannot be reserved outside the sales window."),
                    ReserveError.SoldOut => (StatusCodes.Status409Conflict, "Tickets unavailable", "The requested quantity is no longer available."),
                    ReserveError.TierUnavailable => (StatusCodes.Status400BadRequest, "Invalid reservation", "Quantity must be greater than zero."),
                    _ => (StatusCodes.Status500InternalServerError, "Unexpected error", (string?)null),
                };
                return ApiResults.Problem(http, status, title, detail);
            }

            return Results.Created(
                $"/api/v1/reservations/{result.ReservationId}",
                new
                {
                    reservationId = result.ReservationId,
                    expiresAt = SaTime.Format(result.ExpiresAt!.Value),
                    amountCents = result.AmountCents,
                    currency = "ZAR",
                });
        });
    }
}
