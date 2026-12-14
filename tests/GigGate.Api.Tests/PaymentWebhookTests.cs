using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class PaymentWebhookTests(PostgresFixture pg) : IAsyncLifetime
{
    // Every test starts from empty tables, so tests cannot see each other's leftovers.
    public Task InitializeAsync() => pg.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static DateTimeOffset Now => Seed.Now;

    // AC-002: the same webhook delivered three times (here, at the same moment) records one payment.
    [Fact]
    public async Task The_same_webhook_delivered_three_times_records_one_payment()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, quantity: 2, Now);
        var body = Hooks.Body("evt_triple", "payment.succeeded", reservationId, "pay_triple", amount);

        var results = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => Hooks.DeliverAsync(pg, body, Now.AddMinutes(1))));

        Assert.Single(results, r => r.Status == WebhookStatus.Processed && r.Outcome == "accepted");
        Assert.Equal(2, results.Count(r => r.Status == WebhookStatus.Duplicate));

        await using var db = pg.CreateDb();
        Assert.Equal(1, await db.Payments.CountAsync(p => p.ReservationId == reservationId && p.Status == PaymentStatus.Accepted));
        Assert.Equal(2, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
        Assert.Equal(0, await db.Refunds.CountAsync(r => r.ReservationId == reservationId));

        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(2, ev.Sold);
        Assert.Equal(0, ev.Held);
        Assert.Equal(1, await db.WebhookEvents.CountAsync(w => w.Id == "evt_triple"));
    }

    [Fact]
    public async Task Redelivery_one_after_another_is_acknowledged_without_repeating_the_effect()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, 1, Now);
        var body = Hooks.Body("evt_seq", "payment.succeeded", reservationId, "pay_seq", amount);

        var first = await Hooks.DeliverAsync(pg, body, Now.AddMinutes(1));
        var second = await Hooks.DeliverAsync(pg, body, Now.AddMinutes(2));

        Assert.Equal("accepted", first.Outcome);
        Assert.Equal(WebhookStatus.Duplicate, second.Status);

        await using var db = pg.CreateDb();
        Assert.Equal(1, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
    }

    [Fact]
    public async Task An_invalid_signature_is_rejected_and_changes_nothing()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, 1, Now);
        var body = Hooks.Body("evt_forged", "payment.succeeded", reservationId, "pay_forged", amount);

        var result = await Hooks.DeliverAsync(pg, body, Now.AddMinutes(1), signWith: "wrong-secret");

        Assert.Equal(WebhookStatus.InvalidSignature, result.Status);
        await using var db = pg.CreateDb();
        Assert.Equal(0, await db.Payments.CountAsync(p => p.ReservationId == reservationId));
        Assert.Equal(0, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
        Assert.Equal(0, await db.WebhookEvents.CountAsync(w => w.Id == "evt_forged"));
    }

    [Fact]
    public async Task A_tampered_body_fails_the_signature()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, 1, Now);
        var signedBody = Hooks.Body("evt_tamper", "payment.succeeded", reservationId, "pay_tamper", amount);
        var header = WebhookSignature.Header(Seed.WebhookSecretValue, Now, signedBody);
        var tamperedBody = Hooks.Body("evt_tamper", "payment.succeeded", reservationId, "pay_tamper", amount - 1);

        await using var db = pg.CreateDb();
        var result = await new PaymentWebhookService(db, new WebhookSecret(Seed.WebhookSecretValue))
            .HandleAsync(tamperedBody, header, Now);

        Assert.Equal(WebhookStatus.InvalidSignature, result.Status);
    }

    // AC-003: late payment + sold out => refund record, no ticket.
    [Fact]
    public async Task A_late_payment_on_a_sold_out_event_records_a_refund_and_issues_no_ticket()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        var (lateReservation, amount) = await Seed.ReserveAsync(pg, eventId, tierId, quantity: 10, Now);

        // The hold lapses and is released by the worker...
        await using (var sweepDb = pg.CreateDb())
            Assert.Equal(1, await new ExpiryService(sweepDb).ReleaseExpiredAsync(Now.AddMinutes(11)));

        // ...and someone else takes every ticket.
        await Seed.ReserveAsync(pg, eventId, tierId, quantity: 10, Now.AddMinutes(11));

        // Now the first customer's payment finally arrives.
        var body = Hooks.Body("evt_late", "payment.succeeded", lateReservation, "pay_late", amount);
        var result = await Hooks.DeliverAsync(pg, body, Now.AddMinutes(12));

        Assert.Equal("refunded_late_payment", result.Outcome);
        await using var db = pg.CreateDb();
        var refund = await db.Refunds.SingleAsync(r => r.ReservationId == lateReservation);
        Assert.Equal(amount, refund.AmountCents);
        Assert.Equal(0, await db.Tickets.CountAsync(t => t.ReservationId == lateReservation));
        Assert.Equal(PaymentStatus.Refunded, (await db.Payments.SingleAsync(p => p.ReservationId == lateReservation)).Status);

        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(10, ev.Held); // still the second customer's hold, untouched
        Assert.Equal(0, ev.Sold);
        Assert.Equal(ReservationStatus.Expired, (await db.Reservations.SingleAsync(r => r.Id == lateReservation)).Status);
    }

    [Fact]
    public async Task A_late_payment_that_arrives_before_the_sweep_releases_the_hold_and_is_refunded()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, 3, Now);

        var body = Hooks.Body("evt_unswept", "payment.succeeded", reservationId, "pay_unswept", amount);
        var result = await Hooks.DeliverAsync(pg, body, Now.AddMinutes(11)); // expired, worker has not run

        Assert.Equal("refunded_late_payment", result.Outcome);
        await using var db = pg.CreateDb();
        var ev = await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        Assert.Equal(0, ev.Held); // hold released exactly once
        Assert.Equal(0, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
    }

    [Fact]
    public async Task A_failed_notification_arriving_after_success_is_ignored()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, 1, Now);

        await Hooks.DeliverAsync(pg, Hooks.Body("evt_ok", "payment.succeeded", reservationId, "pay_ooo", amount), Now.AddMinutes(1));
        var late = await Hooks.DeliverAsync(pg, Hooks.Body("evt_fail", "payment.failed", reservationId, "pay_ooo", amount), Now.AddMinutes(2));

        Assert.Equal("ignored_payment_failed", late.Outcome);
        await using var db = pg.CreateDb();
        Assert.Equal(PaymentStatus.Accepted, (await db.Payments.SingleAsync(p => p.ReservationId == reservationId)).Status);
        Assert.Equal(1, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
    }

    // FR-036
    [Fact]
    public async Task A_second_payment_for_an_already_paid_reservation_is_refunded()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        var (reservationId, amount) = await Seed.ReserveAsync(pg, eventId, tierId, 1, Now);

        await Hooks.DeliverAsync(pg, Hooks.Body("evt_a", "payment.succeeded", reservationId, "pay_a", amount), Now.AddMinutes(1));
        var second = await Hooks.DeliverAsync(pg, Hooks.Body("evt_b", "payment.succeeded", reservationId, "pay_b", amount), Now.AddMinutes(2));

        Assert.Equal("refunded_duplicate_payment", second.Outcome);
        await using var db = pg.CreateDb();
        Assert.Equal(1, await db.Payments.CountAsync(p => p.ReservationId == reservationId && p.Status == PaymentStatus.Accepted));
        Assert.Equal(1, await db.Tickets.CountAsync(t => t.ReservationId == reservationId));
    }

    [Fact]
    public async Task A_payment_for_an_unknown_reservation_is_recorded_safely_and_changes_no_money_state()
    {
        var body = Hooks.Body("evt_unknown", "payment.succeeded", Guid.NewGuid(), "pay_unknown", 100);

        var result = await Hooks.DeliverAsync(pg, body, Now);

        Assert.Equal("rejected_unknown_reservation", result.Outcome);
        await using var db = pg.CreateDb();
        Assert.Equal(0, await db.Payments.CountAsync(p => p.ProviderReference == "pay_unknown"));
        Assert.Equal(1, await db.WebhookEvents.CountAsync(w => w.Id == "evt_unknown"));
    }
}
