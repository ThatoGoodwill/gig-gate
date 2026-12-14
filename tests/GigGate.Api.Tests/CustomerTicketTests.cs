using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class CustomerTicketTests(PostgresFixture pg) : IAsyncLifetime
{
    public Task InitializeAsync() => pg.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Customer_sees_only_their_issued_tickets_with_valid_signed_qr_payloads()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        var ownerId = Guid.NewGuid();
        var otherCustomerId = Guid.NewGuid();
        Guid reservationId;

        await using (var db = pg.CreateDb())
        {
            var reservation = await new ReservationService(db)
                .ReserveAsync(eventId, tierId, ownerId, quantity: 2, Seed.Now);
            Assert.True(reservation.Ok);
            reservationId = reservation.ReservationId!.Value;

            // Apply a successful payment using the same production webhook path that issues tickets.
            var body = Hooks.Body("evt_ticket_list", "payment.succeeded", reservationId, "pay_ticket_list", reservation.AmountCents!.Value);
            var result = await Hooks.DeliverAsync(pg, body, Seed.Now.AddMinutes(1));
            Assert.Equal("accepted", result.Outcome);
        }

        await using (var db = pg.CreateDb())
        {
            var otherReservation = await new ReservationService(db)
                .ReserveAsync(eventId, tierId, otherCustomerId, quantity: 1, Seed.Now.AddMinutes(2));
            Assert.True(otherReservation.Ok);
            var body = Hooks.Body("evt_other_ticket", "payment.succeeded", otherReservation.ReservationId!.Value, "pay_other_ticket", otherReservation.AmountCents!.Value);
            Assert.Equal("accepted", (await new PaymentWebhookService(db, new WebhookSecret(Seed.WebhookSecretValue))
                .HandleAsync(body, WebhookSignature.Header(Seed.WebhookSecretValue, Seed.Now.AddMinutes(3), body), Seed.Now.AddMinutes(3))).Outcome);
        }

        await using var queryDb = pg.CreateDb();
        var signer = new QrTicketSigner(new QrSecret(Seed.QrSecretValue));
        var mine = await new CustomerTicketService(queryDb, signer).ListMineAsync(ownerId);

        Assert.Equal(2, mine.Count);
        Assert.All(mine, ticket =>
        {
            Assert.Equal(eventId, ticket.EventId);
            Assert.Equal("Amapiano Sunday", ticket.EventName);
            Assert.Equal("Community Hall", ticket.Venue);
            Assert.Equal("General", ticket.TierName);
            Assert.Equal(Seed.PriceCents, ticket.PriceCents);
            Assert.Equal(Seed.PriceCents * 2, ticket.OrderAmountCents);
            Assert.Equal("ZAR", ticket.Currency);
            Assert.Equal("issued", ticket.Status);
            Assert.True(signer.TryVerify(ticket.QrPayload, out var ticketId, out var qrEventId));
            Assert.Equal(ticket.TicketId, ticketId);
            Assert.Equal(eventId, qrEventId);
        });
    }

    [Fact]
    public async Task Customer_with_no_tickets_gets_an_empty_list()
    {
        var (_, _) = await Seed.EventAsync(pg, capacity: 10);
        await using var db = pg.CreateDb();

        var result = await new CustomerTicketService(db, new QrTicketSigner(new QrSecret(Seed.QrSecretValue)))
            .ListMineAsync(Guid.NewGuid());

        Assert.Empty(result);
    }
}
