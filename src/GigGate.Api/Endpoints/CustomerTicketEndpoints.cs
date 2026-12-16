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

        routes.MapGet("/api/v1/me/tickets/page", async (
            HttpContext http,
            CustomerTicketService tickets,
            int? page,
            int? pageSize,
            string? status,
            string? search,
            CancellationToken ct) =>
        {
            var filter = string.IsNullOrWhiteSpace(status)
                ? "all"
                : status.Trim().ToLowerInvariant();

            if (filter is not ("all" or "upcoming" or "used" or "refunded"))
            {
                return Results.BadRequest(new
                {
                    title = "Invalid ticket filter",
                    detail = "Use all, upcoming, used or refunded."
                });
            }

            if (search?.Length > 100)
            {
                return Results.BadRequest(new
                {
                    title = "Search is too long",
                    detail = "Search must be 100 characters or fewer."
                });
            }

            var result = await tickets.ListMinePageAsync(
                http.User.UserId(),
                page ?? 1,
                pageSize ?? 25,
                filter,
                search,
                ct);

            return Results.Ok(result);
        }).RequireAuthorization();
    }
}
