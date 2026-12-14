using GigGate.Api.Application;

namespace GigGate.Api.Endpoints;

public static class CheckoutEndpoints
{
    public static void MapCheckout(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/v1/reservations/{reservationId:guid}/checkout", async (
            Guid reservationId,
            HttpContext http,
            CheckoutService checkout,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            var result = await checkout.StartAsync(reservationId, http.User.UserId(), clock.GetUtcNow(), ct);
            return result.Ok
                ? Results.Accepted($"/api/v1/reservations/{reservationId}/checkout",
                    new { reservationId, providerReference = result.Value!.ProviderReference, status = result.Value.Status })
                : ApiResults.Fail(http, result.Kind, result.Message);
        }).RequireAuthorization();
    }
}
