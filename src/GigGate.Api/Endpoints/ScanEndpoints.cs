using GigGate.Api.Application;
using GigGate.Api.Domain;

namespace GigGate.Api.Endpoints;

public sealed record ScanTicketRequest(string? QrPayload);

/// <summary>Door admission is restricted to DoorStaff for the selected event (UC-013 / UC-014).</summary>
public static class ScanEndpoints
{
    public static void MapScanning(this IEndpointRouteBuilder routes)
    {
        var secured = routes.MapGroup("/api/v1").RequireAuthorization();

        secured.MapPost("/events/{eventId:guid}/scan", async (
            Guid eventId,
            ScanTicketRequest request,
            HttpContext http,
            EventAccess access,
            ScanService scanner,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            var staffId = http.User.UserId();
            if (!await access.HasRoleAsync(eventId, staffId, EventRole.DoorStaff, ct))
                return ApiResults.Problem(http, StatusCodes.Status403Forbidden, "Forbidden",
                    "Only door staff assigned to this event can scan tickets.");

            var result = await scanner.ScanAsync(eventId, request.QrPayload, staffId, clock.GetUtcNow(), ct);
            return result switch
            {
                ScanResult.Admitted => Results.Ok(new { status = "admitted" }),
                ScanResult.InvalidSignature => ApiResults.Problem(http, StatusCodes.Status400BadRequest, "Invalid ticket", "The QR code is invalid."),
                ScanResult.WrongEvent => ApiResults.Problem(http, StatusCodes.Status409Conflict, "Wrong event", "This ticket belongs to another event."),
                ScanResult.NotFound => ApiResults.Problem(http, StatusCodes.Status404NotFound, "Ticket not found"),
                ScanResult.AlreadyAdmitted => ApiResults.Problem(http, StatusCodes.Status409Conflict, "Already admitted", "This ticket has already been used."),
                ScanResult.Refunded => ApiResults.Problem(http, StatusCodes.Status409Conflict, "Ticket refunded", "A refunded ticket cannot be admitted."),
                _ => ApiResults.Problem(http, StatusCodes.Status500InternalServerError, "Unexpected error"),
            };
        });
    }
}
