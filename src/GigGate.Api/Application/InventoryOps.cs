using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

/// <summary>
/// The only places that move the held/sold counters after a reservation exists.
/// None of these manage a transaction: callers wrap them so the status change and the
/// counter change commit or roll back together.
/// </summary>
public static class InventoryOps
{
    /// <summary>
    /// Active -> Expired, and give the held tickets back. The conditional UPDATE means that when two
    /// workers (or a worker and a webhook) race, exactly one gets rows-affected = 1 and releases.
    /// </summary>
    public static async Task<bool> ExpireIfDueAsync(GigGateDb db, Reservation r, DateTimeOffset now, CancellationToken ct)
    {
        var active = (int)ReservationStatus.Active;
        var expired = (int)ReservationStatus.Expired;

        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Reservations"
               SET "Status" = {expired}
             WHERE "Id" = {r.Id} AND "Status" = {active} AND "ExpiresAt" <= {now}
            """, ct);
        if (rows == 0) return false;

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Events" SET "Held" = "Held" - {r.Quantity} WHERE "Id" = {r.EventId}""", ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "TicketTiers" SET "Held" = "Held" - {r.Quantity} WHERE "Id" = {r.TierId}""", ct);
        return true;
    }

    /// <summary>Held -> Sold. Total (Sold + Held) is unchanged, so this can never oversell.</summary>
    public static async Task ConvertHeldToSoldAsync(GigGateDb db, Reservation r, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Events" SET "Held" = "Held" - {r.Quantity}, "Sold" = "Sold" + {r.Quantity}
             WHERE "Id" = {r.EventId}
            """, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "TicketTiers" SET "Held" = "Held" - {r.Quantity}, "Sold" = "Sold" + {r.Quantity}
             WHERE "Id" = {r.TierId}
            """, ct);
    }
}
