using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

/// <summary>
/// The whole purchase with nothing faked on the payment side: the API's checkout calls the real mock provider,
/// and the real mock provider calls the API's webhook endpoint. They reach each other in memory, so no ports are needed.
/// The provider is told to misbehave: every webhook is sent three times at once, and a stale failure follows the success.
/// </summary>
[Collection("postgres")]
public sealed class EndToEndPaymentFlowTests(PostgresFixture pg) : IAsyncLifetime
{
    private MockPaymentsFactory _mock = null!;
    private GigGateApiFactory _api = null!;

    public async Task InitializeAsync()
    {
        await pg.ResetAsync();

        // Each service is given a handler that reaches the other one directly.
        _mock = new MockPaymentsFactory(() => _api.Server.CreateHandler(), duplicates: 2, outOfOrder: true);
        _api = new GigGateApiFactory(pg.ConnectionString, () => _mock.Server.CreateHandler());
        _ = _mock.Server; // start both now rather than in the middle of a request
        _ = _api.Server;
    }

    public Task DisposeAsync()
    {
        _api.Dispose();
        _mock.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task A_purchase_through_the_mock_provider_with_duplicate_and_stale_webhooks_ends_in_one_payment_and_one_admission()
    {
        var organiser = await ApiTestClient.SignedInAsync(_api, "organiser@example.com");
        var customer = await ApiTestClient.SignedInAsync(_api, "customer@example.com");
        var door = await ApiTestClient.SignedInAsync(_api, "door@example.com");
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, _api.Clock.GetUtcNow(), capacity: 10, priceCents: 15000);
        await FlowClient.AddDoorStaffAsync(organiser, eventId, "door@example.com");

        // 1. Reserve two tickets: R300.00 held for ten minutes.
        var (reservationId, amount) = await FlowClient.ReserveOkAsync(customer, eventId, tierId, quantity: 2);
        Assert.Equal(30000, amount);

        // 2. Start checkout. The API asks the mock provider to take the payment and returns at once.
        var checkout = await customer.PostAsync($"/api/v1/reservations/{reservationId}/checkout", null);
        Assert.Equal(HttpStatusCode.Accepted, checkout.StatusCode);
        var providerReference = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("providerReference").GetString()!;

        // 3. The provider now sends payment.succeeded three times at once, then a stale payment.failed three times.
        //    Duplicates share an event id, so exactly two distinct events should end up in the ledger.
        await FlowClient.WaitForAsync(async () =>
        {
            await using var db = pg.CreateDb();
            return await db.WebhookEvents.CountAsync() >= 2;
        }, "both the success and the stale failure webhook to be processed");
        await Task.Delay(500); // let the remaining duplicate copies finish; they must all be no-ops

        await using var check = pg.CreateDb();
        var payment = await check.Payments.AsNoTracking().SingleAsync(); // exactly one payment row in total
        Assert.Equal(providerReference, payment.ProviderReference);
        Assert.Equal(PaymentStatus.Accepted, payment.Status);
        Assert.Equal(amount, payment.AmountCents);
        Assert.Equal(0, await check.Refunds.CountAsync());
        Assert.Equal(2, await check.Tickets.CountAsync(t => t.ReservationId == reservationId));

        var ledger = await check.WebhookEvents.AsNoTracking().ToDictionaryAsync(w => w.Type, w => w.Outcome);
        Assert.Equal(2, ledger.Count);
        Assert.Equal("accepted", ledger["payment.succeeded"]);
        Assert.Equal("ignored_payment_failed", ledger["payment.failed"]);

        var ev = await check.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(2, ev.Sold);
        Assert.Equal(0, ev.Held);

        // 4. The customer's wallet shows two tickets, and the door admits one of them exactly once.
        var tickets = await FlowClient.TicketsAsync(customer);
        Assert.Equal(2, tickets.Count);

        var first = await door.PostAsJsonAsync($"/api/v1/events/{eventId}/scan", new { qrPayload = tickets[0].Qr });
        var replay = await door.PostAsJsonAsync($"/api/v1/events/{eventId}/scan", new { qrPayload = tickets[0].Qr });
        var other = await door.PostAsJsonAsync($"/api/v1/events/{eventId}/scan", new { qrPayload = tickets[1].Qr });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode); // the second ticket is a different ticket and is still valid
    }
}
