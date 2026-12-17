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

public sealed record CustomerTicketPage(
    IReadOnlyList<CustomerTicketView> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>Returns only tickets owned by the signed-in customer. QR payloads contain signed opaque IDs only.</summary>
public sealed class CustomerTicketService(GigGateDb db, QrTicketSigner signer)
{
    // Keep this existing array endpoint for checkout polling and existing API clients.
    public async Task<IReadOnlyList<CustomerTicketView>> ListMineAsync(
        Guid customerId,
        CancellationToken ct = default)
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

        return rows.Select(row => ToView(
            row.Id,
            row.ReservationId,
            row.EventId,
            row.Name,
            row.Venue,
            row.CoverImageUrl,
            row.TierName,
            row.PriceCents,
            row.AmountCents,
            row.Status)).ToList();
    }

    public async Task<CustomerTicketPage> ListMinePageAsync(
        Guid customerId,
        int page,
        int pageSize,
        string status,
        string? search,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query =
            from ticket in db.Tickets.AsNoTracking()
            join ev in db.Events.AsNoTracking() on ticket.EventId equals ev.Id
            join tier in db.TicketTiers.AsNoTracking() on ticket.TierId equals tier.Id
            join reservation in db.Reservations.AsNoTracking() on ticket.ReservationId equals reservation.Id
            where ticket.OwnerId == customerId
            select new
            {
                ticket.Id,
                ticket.ReservationId,
                ticket.EventId,
                EventName = ev.Name,
                ev.Venue,
                ev.CoverImageUrl,
                TierName = tier.Name,
                tier.PriceCents,
                reservation.AmountCents,
                ticket.Status,
            };

        query = status.ToLowerInvariant() switch
        {
            "upcoming" => query.Where(x => x.Status == TicketStatus.Issued),
            "used" => query.Where(x => x.Status == TicketStatus.Admitted),
            "refunded" => query.Where(x => x.Status == TicketStatus.Refunded),
            _ => query,
        };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var pattern = $"%{term}%";

            if (Guid.TryParse(term, out var ticketId))
            {
                query = query.Where(x =>
                    EF.Functions.ILike(x.EventName, pattern) || x.Id == ticketId);
            }
            else
            {
                query = query.Where(x => EF.Functions.ILike(x.EventName, pattern));
            }
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var rows = await query
            .OrderBy(x => x.EventName)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(row => ToView(
            row.Id,
            row.ReservationId,
            row.EventId,
            row.EventName,
            row.Venue,
            row.CoverImageUrl,
            row.TierName,
            row.PriceCents,
            row.AmountCents,
            row.Status)).ToList();

        return new CustomerTicketPage(items, totalCount, page, pageSize, totalPages);
    }

    private CustomerTicketView ToView(
        Guid ticketId,
        Guid reservationId,
        Guid eventId,
        string eventName,
        string venue,
        string? coverImageUrl,
        string tierName,
        long priceCents,
        long orderAmountCents,
        TicketStatus status) =>
        new(
            ticketId,
            reservationId,
            eventId,
            eventName,
            venue,
            coverImageUrl,
            tierName,
            priceCents,
            orderAmountCents,
            "ZAR",
            status.ToString().ToLowerInvariant(),
            signer.Sign(ticketId, eventId));
}
