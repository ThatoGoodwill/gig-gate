using GigGate.Api.Application;

namespace GigGate.Api.Endpoints;

public static class EventEndpoints
{
    public static void MapEvents(this IEndpointRouteBuilder routes)
    {
        // Public discovery: no sign-in needed (FR-015, FR-016).
        routes.MapGet("/api/v1/events", async (DiscoveryService discovery, CancellationToken ct) =>
            Results.Ok(await discovery.ListPublishedAsync(ct)));

        routes.MapGet("/api/v1/events/{eventId:guid}", async (Guid eventId, DiscoveryService discovery, HttpContext http, CancellationToken ct) =>
            await discovery.GetPublishedAsync(eventId, ct) is { } detail
                ? Results.Ok(detail)
                : ApiResults.Problem(http, StatusCodes.Status404NotFound, "Not found", "No published event has that id."));

        // Everything below needs a signed-in user; the event-level role is then checked inside the service.
        var secured = routes.MapGroup("/api/v1").RequireAuthorization();

        secured.MapGet("/me/events", async (HttpContext http, EventService events, CancellationToken ct) =>
            Results.Ok(await events.ListMineAsync(http.User.UserId(), ct)));

        secured.MapPost("/events", async (CreateEventRequest req, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.CreateAsync(http.User.UserId(), req, ct);
            return result.Ok
                ? Results.Created($"/api/v1/events/{result.Value}", new { id = result.Value })
                : ApiResults.Fail(http, result.Kind, result.Message);
        });

        secured.MapPost("/events/{eventId:guid}/tiers", async (
            Guid eventId, CreateTierRequest req, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.AddTierAsync(eventId, http.User.UserId(), req, ct);
            return result.Ok
                ? Results.Created($"/api/v1/events/{eventId}", new { id = result.Value })
                : ApiResults.Fail(http, result.Kind, result.Message);
        });

        secured.MapPost("/events/{eventId:guid}/publish", async (
            Guid eventId, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.PublishAsync(eventId, http.User.UserId(), ct);
            return result.Ok ? Results.NoContent() : ApiResults.Fail(http, result.Kind, result.Message);
        });

        secured.MapGet("/events/{eventId:guid}/members", async (
            Guid eventId, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.ListMembersAsync(eventId, http.User.UserId(), ct);
            return result.Ok ? Results.Ok(result.Value) : ApiResults.Fail(http, result.Kind, result.Message);
        });

        secured.MapPost("/events/{eventId:guid}/members", async (
            Guid eventId, AddMemberRequest req, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.AddMemberAsync(eventId, http.User.UserId(), req, ct);
            return result.Ok ? Results.NoContent() : ApiResults.Fail(http, result.Kind, result.Message);
        });
    }
}
