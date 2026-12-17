using GigGate.Api.Application;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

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

        // Public image reads use opaque, server-generated names; uploads are organiser-only.
        routes.MapGet("/api/v1/event-images/{fileName}", async (
            string fileName, HttpContext http, GigGateDb db, IConfiguration configuration, CancellationToken ct) =>
        {
            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            if (fileName != Path.GetFileName(fileName) ||
                !Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _))
            {
                http.Response.Headers.CacheControl = "no-store";
                return Results.NotFound();
            }
            var contentType = extension switch
            {
                ".jpg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", _ => null,
            };
            if (contentType is null)
            {
                http.Response.Headers.CacheControl = "no-store";
                return Results.NotFound();
            }

            var stored = await db.EventImages.AsNoTracking()
                .Where(i => i.FileName == fileName)
                .Select(i => new { i.ContentType, i.Data })
                .FirstOrDefaultAsync(ct);
            if (stored is not null)
            {
                http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return Results.Bytes(stored.Data, stored.ContentType);
            }

            // Backward compatibility for uploads created before ADR 0006.
            var root = configuration["GigGate:UploadsPath"] ?? Path.Combine(AppContext.BaseDirectory, "uploads");
            var legacyPath = Path.Combine(root, fileName);
            if (File.Exists(legacyPath))
            {
                http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
                http.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return Results.File(legacyPath, contentType, enableRangeProcessing: true);
            }

            http.Response.Headers.CacheControl = "no-store";
            return Results.NotFound();
        }).AllowAnonymous();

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


        secured.MapPut("/events/{eventId:guid}", async (
            Guid eventId, UpdateEventRequest req, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.UpdateAsync(eventId, http.User.UserId(), req, ct);
            return result.Ok ? Results.NoContent() : ApiResults.Fail(http, result.Kind, result.Message);
        });

        secured.MapDelete("/events/{eventId:guid}", async (
            Guid eventId, HttpContext http, EventService events, CancellationToken ct) =>
        {
            var result = await events.DeleteAsync(eventId, http.User.UserId(), ct);
            return result.Ok ? Results.NoContent() : ApiResults.Fail(http, result.Kind, result.Message);
        });

        secured.MapPost("/events/{eventId:guid}/image", async (
            Guid eventId, HttpRequest request, HttpContext http, EventAccess access, GigGateDb db,
            TimeProvider time, CancellationToken ct) =>
        {
            if (!await access.HasRoleAsync(eventId, http.User.UserId(), EventRole.Organiser, ct))
                return ApiResults.Problem(http, StatusCodes.Status403Forbidden, "Forbidden", "Only an organiser can upload this event image.");
            if (!request.HasFormContentType)
                return ApiResults.Problem(http, StatusCodes.Status415UnsupportedMediaType, "Unsupported media type", "Send a multipart form with a file field.");
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null || file.Length is < 1 or > 5_242_880)
                return ApiResults.Problem(http, StatusCodes.Status400BadRequest, "Invalid image", "Choose an image up to 5 MB.");

            await using var input = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            string? extension = null;
            if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) extension = ".jpg";
            else if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) extension = ".png";
            else if (bytes.Length >= 12 && System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP") extension = ".webp";
            if (extension is null)
                return ApiResults.Problem(http, StatusCodes.Status400BadRequest, "Invalid image", "Use a valid JPEG, PNG or WebP image.");

            var fileName = $"{Guid.NewGuid():N}{extension}";
            var imageUrl = $"/api/event-images/{fileName}";
            var contentType = extension switch { ".jpg" => "image/jpeg", ".png" => "image/png", _ => "image/webp" };

            // Keep the image row and event URL in the same transaction.
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var previousUrl = await db.Events.Where(e => e.Id == eventId)
                .Select(e => e.CoverImageUrl).FirstOrDefaultAsync(ct);
            if (previousUrl is null && !await db.Events.AnyAsync(e => e.Id == eventId, ct))
                return ApiResults.Problem(http, StatusCodes.Status404NotFound, "Not found", "Event not found.");

            db.EventImages.Add(new EventImage
            {
                FileName = fileName,
                ContentType = contentType,
                Data = bytes,
                CreatedAt = time.GetUtcNow(),
            });
            await db.SaveChangesAsync(ct);

            var updated = await db.Events.Where(e => e.Id == eventId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.CoverImageUrl, imageUrl), ct);
            if (updated == 0)
            {
                await transaction.RollbackAsync(ct);
                return ApiResults.Problem(http, StatusCodes.Status404NotFound, "Not found", "Event not found.");
            }

            var previousName = previousUrl is null ? null : previousUrl[(previousUrl.LastIndexOf('/') + 1)..];
            if (!string.IsNullOrEmpty(previousName) &&
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(previousName), "N", out _))
                await db.EventImages.Where(i => i.FileName == previousName).ExecuteDeleteAsync(ct);

            await transaction.CommitAsync(ct);
            return Results.Ok(new { coverImageUrl = imageUrl });
        }).DisableAntiforgery();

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
