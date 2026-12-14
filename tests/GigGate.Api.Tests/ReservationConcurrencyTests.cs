using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class ReservationConcurrencyTests(PostgresFixture pg) : IAsyncLifetime
{
    // Every test starts from empty tables, so tests cannot see each other's leftovers.
    public Task InitializeAsync() => pg.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    private async Task<(Guid eventId, Guid tierId)> SeedAsync(int capacity, int alreadySold)
    {
        await using var db = pg.CreateDb();
        var ev = new Event
        {
            Name = "Amapiano Sunday", Venue = "Community Hall", Capacity = capacity,
            SalesStart = Now.AddDays(-1), SalesEnd = Now.AddDays(1), IsPublished = true, Sold = alreadySold,
        };
        var tier = new TicketTier { EventId = ev.Id, Name = "General", PriceCents = 15000, Allocation = capacity, Sold = alreadySold };
        db.AddRange(ev, tier);
        await db.SaveChangesAsync();
        return (ev.Id, tier.Id);
    }

    // AC-001 / NFR-015
    [Fact]
    public async Task Fifty_parallel_checkouts_for_the_last_ten_tickets_reserve_exactly_ten()
    {
        var (eventId, tierId) = await SeedAsync(capacity: 100, alreadySold: 90);

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(async _ =>
        {
            await using var db = pg.CreateDb();
            return await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), 1, Now);
        }));

        Assert.Equal(10, results.Count(r => r.Ok));
        Assert.Equal(40, results.Count(r => !r.Ok && r.Error == ReserveError.SoldOut));

        await using var check = pg.CreateDb();
        var ev = await check.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        var tier = await check.TicketTiers.AsNoTracking().SingleAsync(t => t.Id == tierId);
        Assert.Equal(10, ev.Held);
        Assert.Equal(10, tier.Held);
        Assert.Equal(10, await check.Reservations.CountAsync(r => r.EventId == eventId));
        Assert.True(ev.Sold + ev.Held <= ev.Capacity);
    }

    [Fact]
    public async Task A_rejected_reservation_changes_nothing()
    {
        var (eventId, tierId) = await SeedAsync(capacity: 10, alreadySold: 9);

        await using var db = pg.CreateDb();
        var result = await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), 2, Now);

        Assert.False(result.Ok);
        await using var check = pg.CreateDb();
        Assert.Equal(0, (await check.Events.AsNoTracking().SingleAsync(e => e.Id == eventId)).Held);
        Assert.Equal(0, await check.Reservations.CountAsync(r => r.EventId == eventId));
    }

    [Fact]
    public async Task Reservations_outside_the_sales_window_are_rejected()
    {
        var (eventId, tierId) = await SeedAsync(capacity: 10, alreadySold: 0);

        await using var db = pg.CreateDb();
        var result = await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), 1, Now.AddDays(2));

        Assert.Equal(ReserveError.SalesClosed, result.Error);
    }

    [Fact]
    public async Task A_successful_reservation_expires_ten_minutes_after_creation_and_prices_in_cents()
    {
        var (eventId, tierId) = await SeedAsync(capacity: 10, alreadySold: 0);

        await using var db = pg.CreateDb();
        var result = await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), 2, Now);

        Assert.True(result.Ok);
        Assert.Equal(Now.AddMinutes(10), result.ExpiresAt);
        Assert.Equal(30000, result.AmountCents);
    }
}
