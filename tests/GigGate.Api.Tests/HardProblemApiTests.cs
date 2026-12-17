using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GigGate.Api.Tests;

/// <summary>
/// The four hard problems from the brief, proven through the real HTTP endpoints with real JWT sign-in
/// and a real PostgreSQL. The service-level versions in the other test files prove the database logic;
/// these prove the whole stack a customer, the payment provider or a door scanner actually touches.
/// </summary>
[Collection("postgres")]
public sealed class HardProblemApiTests(PostgresFixture pg) : IAsyncLifetime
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

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    // ---- AC-001: fifty simultaneous requests, ten tickets left ----------------------------------------

    [Fact]
    public async Task AC001_Fifty_simultaneous_reservation_requests_for_the_last_ten_tickets_succeed_exactly_ten_times()
    {
        var organiser = await SignedIn("organiser@example.com");
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, Now, capacity: 10); // exactly ten left
        var secondTierResponse = await organiser.PostAsJsonAsync(
            $"/api/v1/events/{eventId}/tiers", new { name = "VIP", priceCents = 25000L });
        Assert.Equal(HttpStatusCode.Created, secondTierResponse.StatusCode);
        var secondTierId = (await secondTierResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var tierIds = new[] { tierId, secondTierId };

        // Ten real signed-in customers, five requests each: fifty requests in flight at once.
        // Requests are split across two price tiers to prove they share one event inventory pool.
        var customers = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => SignedIn($"customer{i}@example.com")));

        var responses = await FlowClient.RaceAsync(50, i => FlowClient.ReserveAsync(customers[i % 10], eventId, tierIds[i % 2], 1));

        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(40, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var rejected in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            await FlowClient.AssertProblemAsync(rejected, "Tickets unavailable");

        await using var db = pg.CreateDb();
        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(10, ev.Held);
        Assert.Equal(0, ev.Sold);
        Assert.Equal(10, await db.TicketTiers.Where(t => t.EventId == eventId).SumAsync(t => t.Held));
        Assert.Equal(10, await db.Reservations.CountAsync(r => r.EventId == eventId));

        // The public event page tells the same story.
        var detail = await _factory.CreateClient().GetFromJsonAsync<JsonElement>($"/api/v1/events/{eventId}");
        Assert.Equal(0, detail.GetProperty("tiers")[0].GetProperty("available").GetInt32());
    }

    // ---- AC-002: one signed webhook, delivered three times -------------------------------------------

    [Fact]
    public async Task AC002_The_same_signed_webhook_delivered_three_times_produces_one_payment_and_one_set_of_tickets()
    {
        var organiser = await SignedIn("organiser@example.com");
        var customer = await SignedIn("customer@example.com");
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, Now, capacity: 10);
        var (reservationId, amount) = await FlowClient.ReserveOkAsync(customer, eventId, tierId, quantity: 2);

        var body = Hooks.Body("evt_http_triple", "payment.succeeded", reservationId, "pay_http_triple", amount);
        var provider = _factory.CreateClient(); // the payment provider is not a signed-in user: only its signature authenticates it

        var responses = await FlowClient.RaceAsync(3, _ => FlowClient.SendWebhookAsync(provider, Now, body));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode)); // duplicates are acknowledged so the provider stops retrying
        var statuses = new List<string?>();
        foreach (var r in responses)
            statuses.Add((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(1, statuses.Count(s => s == "processed"));
        Assert.Equal(2, statuses.Count(s => s == "duplicate"));

        await using var db = pg.CreateDb();
        Assert.Equal(1, await db.Payments.CountAsync(p => p.ReservationId == reservationId && p.Status == PaymentStatus.Accepted));
        Assert.Equal(1, await db.WebhookEvents.CountAsync(w => w.Id == "evt_http_triple"));
        Assert.Equal(0, await db.Refunds.CountAsync(r => r.ReservationId == reservationId));
        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(2, ev.Sold);
        Assert.Equal(0, ev.Held);

        var tickets = await FlowClient.TicketsAsync(customer);
        Assert.Equal(2, tickets.Count);
        Assert.Equal(2, tickets.Select(t => t.TicketId).Distinct().Count());
    }

    [Fact]
    public async Task A_webhook_with_a_bad_signature_is_rejected_as_problem_json_and_changes_nothing()
    {
        var organiser = await SignedIn("organiser@example.com");
        var customer = await SignedIn("customer@example.com");
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, Now, capacity: 10);
        var (reservationId, amount) = await FlowClient.ReserveOkAsync(customer, eventId, tierId, quantity: 1);

        var body = Hooks.Body("evt_http_forged", "payment.succeeded", reservationId, "pay_http_forged", amount);
        var response = await FlowClient.SendWebhookAsync(_factory.CreateClient(), Now, body, secret: "not-the-real-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await FlowClient.AssertProblemAsync(response);
        await using var db = pg.CreateDb();
        Assert.Equal(0, await db.Payments.CountAsync(p => p.ReservationId == reservationId));
        Assert.Equal(0, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
        Assert.Equal(0, await db.WebhookEvents.CountAsync(w => w.Id == "evt_http_forged"));
    }

    // ---- AC-003: payment arrives after the hold expired and the event sold out -----------------------

    [Fact]
    public async Task AC003_A_late_payment_after_expiry_and_sell_out_is_refunded_and_no_ticket_is_issued()
    {
        // Everyone signs in first: the clock is moved forward later, and a token issued after that would look "not yet valid".
        var organiser = await SignedIn("organiser@example.com");
        var alice = await SignedIn("alice@example.com", "Alice");
        var bob = await SignedIn("bob@example.com", "Bob");
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, Now, capacity: 10);

        var (aliceReservation, aliceAmount) = await FlowClient.ReserveOkAsync(alice, eventId, tierId, quantity: 10); // Alice holds every ticket
        Assert.Equal(HttpStatusCode.Conflict, (await FlowClient.ReserveAsync(bob, eventId, tierId, 1)).StatusCode);   // Bob is turned away

        _factory.Clock.Advance(TimeSpan.FromMinutes(11)); // Alice's ten minutes run out and she has not paid
        using (var scope = _factory.Services.CreateScope())
        {
            var released = await scope.ServiceProvider.GetRequiredService<ExpiryService>().ReleaseExpiredAsync(Now);
            Assert.Equal(1, released);
        }

        var (bobReservation, _) = await FlowClient.ReserveOkAsync(bob, eventId, tierId, quantity: 10); // Bob buys what was released: sold out again

        // Alice's payment finally arrives.
        var late = Hooks.Body("evt_http_late", "payment.succeeded", aliceReservation, "pay_http_late", aliceAmount);
        var response = await FlowClient.SendWebhookAsync(_factory.CreateClient(), Now, late);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("refunded_late_payment", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("outcome").GetString());

        await using var db = pg.CreateDb();
        var refund = await db.Refunds.SingleAsync(r => r.ReservationId == aliceReservation);
        Assert.Equal(aliceAmount, refund.AmountCents);
        Assert.Equal(PaymentStatus.Refunded, (await db.Payments.SingleAsync(p => p.ReservationId == aliceReservation)).Status);
        Assert.Equal(0, await db.Tickets.CountAsync(t => t.ReservationId == aliceReservation));
        Assert.Equal(ReservationStatus.Expired, (await db.Reservations.SingleAsync(r => r.Id == aliceReservation)).Status);
        Assert.Empty(await FlowClient.TicketsAsync(alice));

        // Bob's hold is untouched: Alice's refund did not steal or release his tickets.
        Assert.Equal(ReservationStatus.Active, (await db.Reservations.SingleAsync(r => r.Id == bobReservation)).Status);
        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(10, ev.Held);
        Assert.Equal(0, ev.Sold);
    }

    // ---- AC-004: two door staff scan the same ticket at the same moment -------------------------------

    [Fact]
    public async Task AC004_Simultaneous_scans_of_one_ticket_through_the_door_endpoint_admit_exactly_one_person()
    {
        var organiser = await SignedIn("organiser@example.com");
        var customer = await SignedIn("customer@example.com");
        var door1 = await SignedIn("door1@example.com", "Door One");
        var door2 = await SignedIn("door2@example.com", "Door Two");
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, Now, capacity: 10);
        await FlowClient.AddDoorStaffAsync(organiser, eventId, "door1@example.com");
        await FlowClient.AddDoorStaffAsync(organiser, eventId, "door2@example.com");

        // A real ticket, issued the real way: reserve, then the provider's signed webhook.
        var (reservationId, amount) = await FlowClient.ReserveOkAsync(customer, eventId, tierId, quantity: 1);
        var paid = await FlowClient.SendWebhookAsync(_factory.CreateClient(), Now,
            Hooks.Body("evt_http_scan", "payment.succeeded", reservationId, "pay_http_scan", amount));
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var ticket = Assert.Single(await FlowClient.TicketsAsync(customer));

        // Twenty scans of the same QR code, ten at each door, released together.
        var scans = await FlowClient.RaceAsync(20, i =>
            (i % 2 == 0 ? door1 : door2).PostAsJsonAsync($"/api/v1/events/{eventId}/scan", new { qrPayload = ticket.Qr }));

        Assert.Equal(1, scans.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(19, scans.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var refused in scans.Where(r => r.StatusCode == HttpStatusCode.Conflict))
            await FlowClient.AssertProblemAsync(refused, "Already admitted");

        await using var db = pg.CreateDb();
        var stored = await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.TicketId);
        Assert.Equal(TicketStatus.Admitted, stored.Status);
        Assert.NotNull(stored.AdmittedAt);
        var staff = new[]
        {
            await FlowClient.UserIdAsync(organiser, eventId, "door1@example.com"),
            await FlowClient.UserIdAsync(organiser, eventId, "door2@example.com"),
        };
        Assert.Contains(stored.AdmittedBy!.Value, staff); // the admission names the staff member who got in first
    }
}
