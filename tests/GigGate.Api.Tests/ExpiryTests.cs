using GigGate.Api.Application;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class ExpiryTests(PostgresFixture pg) : IAsyncLifetime
{
    // Every test starts from empty tables, so tests cannot see each other's leftovers.
    public Task InitializeAsync() => pg.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static DateTimeOffset Now => Seed.Now;

    // UC-010 A2: several workers sweeping at once must release each hold exactly once.
    [Fact]
    public async Task Parallel_sweeps_release_every_expired_hold_exactly_once()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        for (var i = 0; i < 12; i++) await Seed.ReserveAsync(pg, eventId, tierId, 2, Now);

        var released = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var db = pg.CreateDb();
            return await new ExpiryService(db).ReleaseExpiredAsync(Now.AddMinutes(11));
        }));

        Assert.Equal(12, released.Sum());

        await using var check = pg.CreateDb();
        var ev = await check.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
        var tier = await check.TicketTiers.AsNoTracking().SingleAsync(t => t.Id == tierId);
        Assert.Equal(0, ev.Held);   // 24 tickets were held; released once, not 4 times
        Assert.Equal(0, tier.Held);
    }

    [Fact]
    public async Task Holds_that_have_not_expired_are_left_alone()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 100);
        await Seed.ReserveAsync(pg, eventId, tierId, 5, Now);

        await using var db = pg.CreateDb();
        var released = await new ExpiryService(db).ReleaseExpiredAsync(Now.AddMinutes(9));

        Assert.Equal(0, released);
        await using var check = pg.CreateDb();
        Assert.Equal(5, (await check.Events.AsNoTracking().SingleAsync(e => e.Id == eventId)).Held);
    }

    [Fact]
    public async Task Released_inventory_can_be_reserved_again()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 4);
        await Seed.ReserveAsync(pg, eventId, tierId, 4, Now);

        await using (var db = pg.CreateDb())
        {
            var blocked = await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), 1, Now.AddMinutes(1));
            Assert.False(blocked.Ok);
        }

        await using (var db = pg.CreateDb())
            await new ExpiryService(db).ReleaseExpiredAsync(Now.AddMinutes(11));

        await using (var db = pg.CreateDb())
        {
            var again = await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), 4, Now.AddMinutes(11));
            Assert.True(again.Ok);
        }
    }
}
