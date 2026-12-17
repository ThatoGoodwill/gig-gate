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

        // Emails one of the caller's own tickets (signed QR attached). Ownership is enforced in the service:
        // another customer's ticket answers 404, exactly like a ticket that does not exist.
        routes.MapPost("/api/v1/me/tickets/{ticketId:guid}/email", async (
            HttpContext http,
            Guid ticketId,
            SendTicketEmailRequest request,
            CustomerTicketEmailService emails,
            CancellationToken ct) =>
        {
            var outcome = await emails.SendAsync(http.User.UserId(), ticketId, request.Email, ct);

            IResult result = outcome switch
            {
                TicketEmailOutcome.Sent => Results.Ok(new SendTicketEmailResponse("sent")),
                TicketEmailOutcome.NotFound => ApiResults.Problem(http, StatusCodes.Status404NotFound,
                    "Ticket not found"),
                TicketEmailOutcome.InvalidEmail => ApiResults.Problem(http, StatusCodes.Status400BadRequest,
                    "Enter a valid email address"),
                TicketEmailOutcome.TicketNotSendable => ApiResults.Problem(http, StatusCodes.Status409Conflict,
                    "This ticket cannot be emailed",
                    "Only tickets that are still valid for entry can be sent by email."),
                TicketEmailOutcome.NotConfigured => ApiResults.Problem(http, StatusCodes.Status503ServiceUnavailable,
                    "Email delivery is not available right now"),
                _ => ApiResults.Problem(http, StatusCodes.Status502BadGateway,
                    "The ticket email could not be sent",
                    "Please try again in a few minutes."),
            };
            return result;
        }).RequireAuthorization();
    }
}

public sealed record SendTicketEmailRequest(string? Email);

public sealed record SendTicketEmailResponse(string Status);
