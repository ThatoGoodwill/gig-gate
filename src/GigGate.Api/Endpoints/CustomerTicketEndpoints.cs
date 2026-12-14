using GigGate.Api.Application;

namespace GigGate.Api.Endpoints;

public static class CustomerTicketEndpoints
{
    public static void MapCustomerTickets(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/v1/me/tickets", async (
            HttpContext http,
            CustomerTicketService tickets,
            CancellationToken ct) =>
            Results.Ok(await tickets.ListMineAsync(http.User.UserId(), ct)))
            .RequireAuthorization();
    }
}
