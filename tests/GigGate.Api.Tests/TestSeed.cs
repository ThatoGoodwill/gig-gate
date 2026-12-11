using System.Text.Json;
using GigGate.Api.Application;
using GigGate.Api.Domain;

namespace GigGate.Api.Tests;

public static class Seed
{
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    public const long PriceCents = 15000;
    public const string WebhookSecretValue = "whsec_test_only";
    public const string QrSecretValue = "qr_test_only";

    public static async Task<(Guid eventId, Guid tierId)> EventAsync(PostgresFixture pg, int capacity, int sold = 0)
    {
        await using var db = pg.CreateDb();
        var ev = new Event
        {
            Name = "Amapiano Sunday", Venue = "Community Hall", Capacity = capacity,
            SalesStart = Now.AddDays(-1), SalesEnd = Now.AddDays(1), IsPublished = true, Sold = sold,
        };
        var tier = new TicketTier { EventId = ev.Id, Name = "General", PriceCents = PriceCents, Allocation = capacity, Sold = sold };
        db.AddRange(ev, tier);
        await db.SaveChangesAsync();
        return (ev.Id, tier.Id);
    }

    public static async Task<(Guid id, long amountCents)> ReserveAsync(
        PostgresFixture pg, Guid eventId, Guid tierId, int quantity, DateTimeOffset at)
    {
        await using var db = pg.CreateDb();
        var r = await new ReservationService(db).ReserveAsync(eventId, tierId, Guid.NewGuid(), quantity, at);
        Assert.True(r.Ok, $"seed reservation failed: {r.Error}");
        return (r.ReservationId!.Value, r.AmountCents!.Value);
    }
}

public static class Hooks
{
    public static byte[] Body(string id, string type, Guid reservationId, string reference, long amountCents) =>
        JsonSerializer.SerializeToUtf8Bytes(new { id, type, reservationId, providerReference = reference, amountCents });

    public static async Task<WebhookResult> DeliverAsync(
        PostgresFixture pg, byte[] body, DateTimeOffset at, string signWith = Seed.WebhookSecretValue)
    {
        await using var db = pg.CreateDb();
        var header = WebhookSignature.Header(signWith, at, body);
        return await new PaymentWebhookService(db, new WebhookSecret(Seed.WebhookSecretValue)).HandleAsync(body, header, at);
    }
}
