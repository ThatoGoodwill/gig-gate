using GigGate.Api.Application;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public sealed record CustomerTicketView(
    Guid TicketId,
    Guid ReservationId,
    Guid EventId,
    string EventName,
    string Venue,
    string? CoverImageUrl,
    string TierName,
    long PriceCents,
    long OrderAmountCents,
    string Currency,
    string Status,
    string QrPayload);

/// <summary>Returns only tickets owned by the signed-in customer. QR payloads contain signed opaque IDs only.</summary>
public sealed class CustomerTicketService(GigGateDb db, QrTicketSigner signer)
{
    public async Task<IReadOnlyList<CustomerTicketView>> ListMineAsync(Guid customerId, CancellationToken ct = default)
    {
        var rows = await (
            from ticket in db.Tickets.AsNoTracking()
            join ev in db.Events.AsNoTracking() on ticket.EventId equals ev.Id
            join tier in db.TicketTiers.AsNoTracking() on ticket.TierId equals tier.Id
            join reservation in db.Reservations.AsNoTracking() on ticket.ReservationId equals reservation.Id
            where ticket.OwnerId == customerId
            orderby ev.Name, ticket.Id
            select new
            {
                ticket.Id,
                ticket.ReservationId,
                ticket.EventId,
                ev.Name,
                ev.Venue,
                ev.CoverImageUrl,
                TierName = tier.Name,
                tier.PriceCents,
                reservation.AmountCents,
                ticket.Status,
            }).ToListAsync(ct);

        return rows.Select(row => new CustomerTicketView(
            row.Id,
            row.ReservationId,
            row.EventId,
            row.Name,
            row.Venue,
            row.CoverImageUrl,
            row.TierName,
            row.PriceCents,
            row.AmountCents,
            "ZAR",
            row.Status.ToString().ToLowerInvariant(),
            signer.Sign(row.Id, row.EventId))).ToList();
    }
}
