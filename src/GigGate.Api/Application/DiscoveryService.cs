using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public sealed record TierView(Guid Id, string Name, long PriceCents, int Available);
public sealed record EventSummary(Guid Id, string Name, string Venue, string SalesStart, string SalesEnd, string? CoverImageUrl);
public sealed record EventDetail(
    Guid Id, string Name, string Description, string Venue, string SalesStart, string SalesEnd,
    bool SalesOpen, IReadOnlyList<TierView> Tiers, string? CoverImageUrl);

/// <summary>UC-005, UC-006. Public, read-only, and only ever shows published events (FR-015, FR-016).</summary>
public sealed class DiscoveryService(GigGateDb db, TimeProvider clock)
{
    public async Task<IReadOnlyList<EventSummary>> ListPublishedAsync(CancellationToken ct = default)
    {
        var rows = await db.Events.AsNoTracking()
            .Where(e => e.IsPublished)
            .OrderBy(e => e.SalesStart)
            .Take(100)
            .Select(e => new { e.Id, e.Name, e.Venue, e.SalesStart, e.SalesEnd, e.CoverImageUrl })
            .ToListAsync(ct);

        return rows.Select(e => new EventSummary(e.Id, e.Name, e.Venue, SaTime.Format(e.SalesStart), SaTime.Format(e.SalesEnd), e.CoverImageUrl)).ToList();
    }

    /// <returns>null when the event does not exist or is still a draft: drafts are invisible to the public.</returns>
    public async Task<EventDetail?> GetPublishedAsync(Guid eventId, CancellationToken ct = default)
    {
        var ev = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId && e.IsPublished, ct);
        if (ev is null) return null;

        var tiers = await db.TicketTiers.AsNoTracking()
            .Where(t => t.EventId == eventId && t.IsActive)
            .OrderBy(t => t.PriceCents)
            .ToListAsync(ct);

        var eventRoom = ev.Capacity - ev.Sold - ev.Held;
        var views = tiers
            .Select(t => new TierView(t.Id, t.Name, t.PriceCents,
                Math.Max(0, Math.Min(t.Allocation - t.Sold - t.Held, eventRoom)))) // a tier can never promise more than the venue has left
            .ToList();

        var now = clock.GetUtcNow();
        return new EventDetail(ev.Id, ev.Name, ev.Description, ev.Venue,
            SaTime.Format(ev.SalesStart), SaTime.Format(ev.SalesEnd), now >= ev.SalesStart && now < ev.SalesEnd, views, ev.CoverImageUrl);
    }
}
