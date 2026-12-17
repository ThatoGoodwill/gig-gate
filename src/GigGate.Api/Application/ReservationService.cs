using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public enum ReserveError { None, EventNotFound, SalesClosed, SoldOut, TierUnavailable }

public enum CancelReservationResult { Cancelled, NotFound, Conflict }

public sealed record ReserveResult(bool Ok, ReserveError Error, Guid? ReservationId, DateTimeOffset? ExpiresAt, long? AmountCents)
{
    public static ReserveResult Fail(ReserveError e) => new(false, e, null, null, null);
}

public sealed class ReservationService(GigGateDb db)
{
    public static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(10);
    public const int MaximumTicketsPerReservation = 10;

    /// <summary>
    /// UC-007. Atomically takes <paramref name="quantity"/> tickets out of availability.
    /// The database decides: each counter is moved by one conditional UPDATE, so concurrent
    /// requests cannot both pass a stale "is there room?" check (ADR 0001).
    /// Lock order is always event first, then tier, so concurrent reservations cannot deadlock.
    /// </summary>
    public async Task<ReserveResult> ReserveAsync(
        Guid eventId, Guid tierId, Guid customerId, int quantity, DateTimeOffset now, CancellationToken ct = default)
    {
        if (quantity is < 1 or > MaximumTicketsPerReservation)
            return ReserveResult.Fail(ReserveError.TierUnavailable);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var eventRows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Events"
               SET "Held" = "Held" + {quantity}
             WHERE "Id" = {eventId}
               AND "IsPublished"
               AND "SalesStart" <= {now}
               AND "SalesEnd" > {now}
               AND "Sold" + "Held" + {quantity} <= "Capacity"
            """, ct);

        if (eventRows == 0)
        {
            await tx.RollbackAsync(ct);
            return ReserveResult.Fail(await DiagnoseEventFailureAsync(eventId, now, ct));
        }

        var tierRows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "TicketTiers"
               SET "Held" = "Held" + {quantity},
                   "Allocation" = (SELECT "Capacity" FROM "Events" WHERE "Id" = {eventId})
             WHERE "Id" = {tierId}
               AND "EventId" = {eventId}
               AND "IsActive"
            """, ct);

        if (tierRows == 0)
        {
            await tx.RollbackAsync(ct); // also undoes the event counter change
            return ReserveResult.Fail(ReserveError.SoldOut);
        }

        var price = await db.TicketTiers.AsNoTracking()
            .Where(t => t.Id == tierId).Select(t => t.PriceCents).SingleAsync(ct);

        var reservation = new Reservation
        {
            EventId = eventId,
            TierId = tierId,
            CustomerId = customerId,
            Quantity = quantity,
            AmountCents = price * quantity,
            Status = ReservationStatus.Active,
            CreatedAt = now,
            ExpiresAt = now + HoldDuration,
        };
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ReserveResult(true, ReserveError.None, reservation.Id, reservation.ExpiresAt, reservation.AmountCents);
    }


    /// <summary>
    /// Cancels an active reservation and releases its event and tier inventory atomically.
    /// Only the customer who owns the reservation can cancel it.
    /// </summary>
    public async Task<CancelReservationResult> CancelAsync(
        Guid reservationId, Guid customerId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var reservation = await db.Reservations.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == reservationId && r.CustomerId == customerId, ct);

        if (reservation is null)
        {
            await tx.RollbackAsync(ct);
            return CancelReservationResult.NotFound;
        }

        var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Reservations"
               SET "Status" = {(int)ReservationStatus.Cancelled}
             WHERE "Id" = {reservationId}
               AND "CustomerId" = {customerId}
               AND "Status" = {(int)ReservationStatus.Active}
            """, ct);

        if (changed == 0)
        {
            await tx.RollbackAsync(ct);
            return CancelReservationResult.Conflict;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Events"
               SET "Held" = "Held" - {reservation.Quantity}
             WHERE "Id" = {reservation.EventId}
               AND "Held" >= {reservation.Quantity}
            """, ct);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "TicketTiers"
               SET "Held" = "Held" - {reservation.Quantity}
             WHERE "Id" = {reservation.TierId}
               AND "Held" >= {reservation.Quantity}
            """, ct);

        await tx.CommitAsync(ct);
        return CancelReservationResult.Cancelled;
    }

    // Only used after the atomic UPDATE has already refused, purely to give the caller a useful reason.
    private async Task<ReserveError> DiagnoseEventFailureAsync(Guid eventId, DateTimeOffset now, CancellationToken ct)
    {
        var ev = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId, ct);
        if (ev is null || !ev.IsPublished) return ReserveError.EventNotFound;
        if (now < ev.SalesStart || now >= ev.SalesEnd) return ReserveError.SalesClosed;
        return ReserveError.SoldOut;
    }
}
