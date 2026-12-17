using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class ReservationAndScanEndpointTests(PostgresFixture pg) : IAsyncLifetime
{
    private GigGateApiFactory _factory = null!;

    public async Task InitializeAsync()
    {
        await pg.ResetAsync();
        _factory = new GigGateApiFactory(pg.ConnectionString);
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private Task<HttpClient> SignedIn(string email, string name = "Test User") =>
        ApiTestClient.SignedInAsync(_factory, email, name);

    private async Task<(Guid EventId, Guid TierId)> PublishedEventAsync(HttpClient organiser, int capacity = 20)
    {
        var now = DateTimeOffset.UtcNow;
        var created = await organiser.PostAsJsonAsync("/api/v1/events", new
        {
            name = "GigGate Endpoint Test",
            description = "Integration test event",
            venue = "Community Hall",
            capacity,
            salesStart = now.AddHours(-1).ToString("O"),
            salesEnd = now.AddHours(1).ToString("O"),
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var eventId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/l2sAAAAASUVORK5CYII=");
        using var image = new ByteArrayContent(png);
        image.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent();
        form.Add(image, "file", "test-cover.png");
        var upload = await organiser.PostAsync($"/api/v1/events/{eventId}/image", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);

        var tier = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers",
            new { name = "General", priceCents = 2500L, allocation = capacity });
        Assert.Equal(HttpStatusCode.Created, tier.StatusCode);

        var published = await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null);
        Assert.Equal(HttpStatusCode.NoContent, published.StatusCode);

        await using var db = pg.CreateDb();
        var tierId = await db.TicketTiers.AsNoTracking()
            .Where(t => t.EventId == eventId).Select(t => t.Id).SingleAsync();
        return (eventId, tierId);
    }

    [Fact]
    public async Task Signed_in_customer_can_reserve_and_receives_a_ten_minute_hold_in_rand_cents()
    {
        var customer = await SignedIn("customer@example.com");
        var organiser = await SignedIn("organiser@example.com");
        var (eventId, tierId) = await PublishedEventAsync(organiser);

        var response = await customer.PostAsJsonAsync($"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 2 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(Guid.Empty, body.GetProperty("reservationId").GetGuid());
        Assert.Equal(5000L, body.GetProperty("amountCents").GetInt64());
        Assert.Equal("ZAR", body.GetProperty("currency").GetString());

        var expiresAt = DateTimeOffset.Parse(body.GetProperty("expiresAt").GetString()!);
        Assert.InRange(expiresAt, DateTimeOffset.UtcNow.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(11));

        await using var db = pg.CreateDb();
        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(2, ev.Held);
    }

    [Fact]
    public async Task Cancelling_reservation_releases_last_ticket_for_another_customer()
    {
        var organiser = await SignedIn("organiser@example.com");
        var customerA = await SignedIn("customer-a@example.com");
        var customerB = await SignedIn("customer-b@example.com");
        var (eventId, tierId) = await PublishedEventAsync(organiser, capacity: 1);

        var firstReservation = await customerA.PostAsJsonAsync(
            $"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 1 });

        Assert.Equal(HttpStatusCode.Created, firstReservation.StatusCode);
        var firstBody = await firstReservation.Content.ReadFromJsonAsync<JsonElement>();
        var reservationId = firstBody.GetProperty("reservationId").GetGuid();

        var blocked = await customerB.PostAsJsonAsync(
            $"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 1 });

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var cancelled = await customerA.DeleteAsync(
            $"/api/v1/reservations/{reservationId}");

        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);

        await using (var db = pg.CreateDb())
        {
            var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
            var tier = await db.TicketTiers.AsNoTracking().SingleAsync(t => t.Id == tierId);
            var reservation = await db.Reservations.AsNoTracking()
                .SingleAsync(r => r.Id == reservationId);

            Assert.Equal(0, ev.Held);
            Assert.Equal(0, tier.Held);
            Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
        }

        var secondReservation = await customerB.PostAsJsonAsync(
            $"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 1 });

        Assert.Equal(HttpStatusCode.Created, secondReservation.StatusCode);

        var repeatedCancellation = await customerA.DeleteAsync(
            $"/api/v1/reservations/{reservationId}");

        Assert.Equal(HttpStatusCode.Conflict, repeatedCancellation.StatusCode);

        await using var finalDb = pg.CreateDb();
        var finalEvent = await finalDb.Events.AsNoTracking()
            .SingleAsync(e => e.Id == eventId);
        var finalTier = await finalDb.TicketTiers.AsNoTracking()
            .SingleAsync(t => t.Id == tierId);

        Assert.Equal(1, finalEvent.Held);
        Assert.Equal(1, finalTier.Held);
    }

    [Fact]
    public async Task Reservation_endpoint_requires_authentication_and_rejects_invalid_quantity()
    {
        var organiser = await SignedIn("organiser@example.com");
        var (eventId, tierId) = await PublishedEventAsync(organiser);
        var anonymous = _factory.CreateClient();

        var unauthorised = await anonymous.PostAsJsonAsync($"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 1 });
        var invalid = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 0 });
        var overLimit = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/reservations",
            new { tierId, quantity = 11 });

        Assert.Equal(HttpStatusCode.Unauthorized, unauthorised.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, overLimit.StatusCode);
    }

    [Fact]
    public async Task Only_assigned_door_staff_can_scan_and_a_ticket_can_be_admitted_once()
    {
        var organiser = await SignedIn("organiser@example.com");
        var doorStaff = await SignedIn("door@example.com");
        var (eventId, tierId) = await PublishedEventAsync(organiser);

        var membership = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/members",
            new { email = "door@example.com", role = "DoorStaff" });
        Assert.Equal(HttpStatusCode.NoContent, membership.StatusCode);

        var ticket = new Ticket
        {
            EventId = eventId,
            TierId = tierId,
            ReservationId = Guid.NewGuid(),
            OwnerId = Guid.NewGuid(),
        };
        await using (var db = pg.CreateDb())
        {
            db.Tickets.Add(ticket);
            await db.SaveChangesAsync();
        }

        var signer = new QrTicketSigner(new QrSecret(Seed.QrSecretValue));
        var qr = signer.Sign(ticket.Id, eventId);

        var forbidden = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/scan",
            new { qrPayload = qr });
        var admitted = await doorStaff.PostAsJsonAsync($"/api/v1/events/{eventId}/scan",
            new { qrPayload = qr });
        var replay = await doorStaff.PostAsJsonAsync($"/api/v1/events/{eventId}/scan",
            new { qrPayload = qr });

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, admitted.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);

        await using var check = pg.CreateDb();
        Assert.Equal(TicketStatus.Admitted,
            (await check.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id)).Status);
    }
}
