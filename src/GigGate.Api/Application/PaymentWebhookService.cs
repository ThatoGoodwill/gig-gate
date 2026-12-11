using System.Text.Json;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public sealed record WebhookPayload(string? Id, string? Type, Guid ReservationId, string? ProviderReference, long AmountCents);

public enum WebhookStatus { InvalidSignature, InvalidPayload, Duplicate, Processed }

public sealed record WebhookResult(WebhookStatus Status, string? Outcome = null);

/// <summary>UC-008 / UC-009. See ADR 0002 for why each step is shaped this way.</summary>
public sealed class PaymentWebhookService(GigGateDb db, WebhookSecret secret)
{
    public async Task<WebhookResult> HandleAsync(
        byte[] rawBody, string? signatureHeader, DateTimeOffset now, CancellationToken ct = default)
    {
        // 1. Nothing is parsed, and nothing touches the database, until the signature is proven.
        if (!WebhookSignature.Verify(secret.Value, signatureHeader, rawBody, now))
            return new WebhookResult(WebhookStatus.InvalidSignature);

        WebhookPayload? p;
        try { p = JsonSerializer.Deserialize<WebhookPayload>(rawBody, JsonSerializerOptions.Web); }
        catch (JsonException) { return new WebhookResult(WebhookStatus.InvalidPayload); }

        if (p is null || string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Type)
            || string.IsNullOrWhiteSpace(p.ProviderReference) || p.ProviderReference.Length > 200 || p.Id.Length > 200)
            return new WebhookResult(WebhookStatus.InvalidPayload);

        // Any exception below disposes the transaction without committing, so the event id is NOT
        // recorded and the provider's retry applies the event (UC-009 A5).
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // 2. Claim the event id. A concurrent duplicate blocks here until we commit, then inserts 0 rows.
        var processing = "processing";
        var claimed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "WebhookEvents" ("Id", "Type", "Outcome", "ReceivedAt")
            VALUES ({p.Id}, {p.Type}, {processing}, {now})
            ON CONFLICT ("Id") DO NOTHING
            """, ct);
        if (claimed == 0)
        {
            await tx.RollbackAsync(ct);
            return new WebhookResult(WebhookStatus.Duplicate);
        }

        var outcome = p.Type switch
        {
            "payment.succeeded" => await ApplySucceededAsync(p, now, ct),
            "payment.failed" => "ignored_payment_failed", // the hold simply runs out (UC-008 A1)
            _ => "ignored_unknown_type",
        };

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "WebhookEvents" SET "Outcome" = {outcome} WHERE "Id" = {p.Id}""", ct);
        await tx.CommitAsync(ct);
        return new WebhookResult(WebhookStatus.Processed, outcome);
    }

    private async Task<string> ApplySucceededAsync(WebhookPayload p, DateTimeOffset now, CancellationToken ct)
    {
        var reservation = await db.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.Id == p.ReservationId, ct);
        if (reservation is null) return "rejected_unknown_reservation"; // recorded for investigation (A3)

        var providerRef = p.ProviderReference!;
        if (await db.Payments.AnyAsync(x => x.ProviderReference == providerRef, ct))
            return "ignored_duplicate_reference";

        if (p.AmountCents != reservation.AmountCents)
            return await RefundAsync(reservation, providerRef, p.AmountCents, "amount_mismatch", now, ct);

        // The single winning transition. Active + not yet expired -> Paid, or nothing happens.
        var active = (int)ReservationStatus.Active;
        var paid = (int)ReservationStatus.Paid;
        var won = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Reservations" SET "Status" = {paid}
             WHERE "Id" = {reservation.Id} AND "Status" = {active} AND "ExpiresAt" > {now}
            """, ct);

        if (won == 1)
        {
            await InventoryOps.ConvertHeldToSoldAsync(db, reservation, ct);

            db.Payments.Add(new Payment
            {
                ReservationId = reservation.Id, ProviderReference = providerRef, AmountCents = p.AmountCents,
                Status = PaymentStatus.Accepted, CreatedAt = now,
            });
            for (var i = 0; i < reservation.Quantity; i++)
            {
                db.Tickets.Add(new Ticket
                {
                    EventId = reservation.EventId, TierId = reservation.TierId,
                    ReservationId = reservation.Id, OwnerId = reservation.CustomerId,
                });
            }
            await db.SaveChangesAsync(ct);
            return "accepted";
        }

        // We lost: either already paid by another payment, or the hold ran out.
        var current = await db.Reservations.AsNoTracking()
            .Where(r => r.Id == reservation.Id).Select(r => r.Status).SingleAsync(ct);

        if (current == ReservationStatus.Paid)
            return await RefundAsync(reservation, providerRef, p.AmountCents, "duplicate_payment", now, ct);

        // Past its expiry but possibly not swept yet: release the hold ourselves, then refund (never revive).
        await InventoryOps.ExpireIfDueAsync(db, reservation, now, ct);
        return await RefundAsync(reservation, providerRef, p.AmountCents, "late_payment", now, ct);
    }

    private async Task<string> RefundAsync(
        Reservation reservation, string providerRef, long amountCents, string reason, DateTimeOffset now, CancellationToken ct)
    {
        db.Payments.Add(new Payment
        {
            ReservationId = reservation.Id, ProviderReference = providerRef, AmountCents = amountCents,
            Status = PaymentStatus.Refunded, CreatedAt = now,
        });
        db.Refunds.Add(new Refund
        {
            ReservationId = reservation.Id, ProviderReference = providerRef, AmountCents = amountCents,
            Reason = reason, CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
        return $"refunded_{reason}";
    }
}
