using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class ScanTests(PostgresFixture pg) : IAsyncLifetime
{
    // Every test starts from empty tables, so tests cannot see each other's leftovers.
    public Task InitializeAsync() => pg.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly QrTicketSigner Signer = new(new QrSecret(Seed.QrSecretValue));

    private async Task<(Guid eventId, Guid ticketId, string qr)> IssuedTicketAsync()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        await using var db = pg.CreateDb();
        var ticket = new Ticket { EventId = eventId, TierId = tierId, ReservationId = Guid.NewGuid(), OwnerId = Guid.NewGuid() };
        db.Add(ticket);
        await db.SaveChangesAsync();
        return (eventId, ticket.Id, Signer.Sign(ticket.Id, eventId));
    }

    private async Task<ScanResult> ScanAsync(Guid eventId, string? qr, Guid? staff = null)
    {
        await using var db = pg.CreateDb();
        return await new ScanService(db, Signer).ScanAsync(eventId, qr, staff ?? Guid.NewGuid(), Seed.Now);
    }

    // AC-004
    [Fact]
    public async Task Simultaneous_scans_of_the_same_ticket_admit_exactly_one_person()
    {
        var (eventId, ticketId, qr) = await IssuedTicketAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => ScanAsync(eventId, qr)));

        Assert.Equal(1, results.Count(r => r == ScanResult.Admitted));
        Assert.Equal(19, results.Count(r => r == ScanResult.AlreadyAdmitted));

        await using var db = pg.CreateDb();
        var ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticketId);
        Assert.Equal(TicketStatus.Admitted, ticket.Status);
        Assert.NotNull(ticket.AdmittedAt);
        Assert.NotNull(ticket.AdmittedBy);
    }

    [Fact]
    public async Task A_screenshot_replayed_after_entry_is_refused()
    {
        var (eventId, _, qr) = await IssuedTicketAsync();

        Assert.Equal(ScanResult.Admitted, await ScanAsync(eventId, qr));
        Assert.Equal(ScanResult.AlreadyAdmitted, await ScanAsync(eventId, qr));
    }

    [Fact]
    public async Task A_forged_or_malformed_qr_is_refused_and_admits_nobody()
    {
        var (eventId, ticketId, qr) = await IssuedTicketAsync();
        var forged = new QrTicketSigner(new QrSecret("attacker-guess")).Sign(ticketId, eventId);

        Assert.Equal(ScanResult.InvalidSignature, await ScanAsync(eventId, forged));
        Assert.Equal(ScanResult.InvalidSignature, await ScanAsync(eventId, qr[..^2] + "xx"));
        Assert.Equal(ScanResult.InvalidSignature, await ScanAsync(eventId, "not-a-ticket"));
        Assert.Equal(ScanResult.InvalidSignature, await ScanAsync(eventId, null));

        await using var db = pg.CreateDb();
        Assert.Equal(TicketStatus.Issued, (await db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticketId)).Status);
    }

    [Fact]
    public async Task A_ticket_for_another_event_is_refused()
    {
        var (_, _, qr) = await IssuedTicketAsync();
        var (otherEventId, _) = await Seed.EventAsync(pg, capacity: 10);

        Assert.Equal(ScanResult.WrongEvent, await ScanAsync(otherEventId, qr));
    }

    [Fact]
    public async Task A_refunded_ticket_cannot_be_admitted()
    {
        var (eventId, ticketId, qr) = await IssuedTicketAsync();
        await using (var db = pg.CreateDb())
        {
            var refunded = (int)TicketStatus.Refunded;
            await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "Tickets" SET "Status" = {refunded} WHERE "Id" = {ticketId}""");
        }

        Assert.Equal(ScanResult.Refunded, await ScanAsync(eventId, qr));
    }

    [Fact]
    public void A_signed_payload_contains_ids_only()
    {
        var ticketId = Guid.NewGuid();
        var eventId = Guid.NewGuid();

        var payload = Signer.Sign(ticketId, eventId);

        Assert.StartsWith($"v1.{ticketId:N}.{eventId:N}.", payload);
        Assert.True(Signer.TryVerify(payload, out var t, out var e));
        Assert.Equal((ticketId, eventId), (t, e));
    }
}
