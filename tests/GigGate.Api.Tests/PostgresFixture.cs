using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace GigGate.Api.Tests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder().WithImage("postgres:17-alpine").Build();

    public string ConnectionString => _pg.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        await using var db = CreateDb();
        await db.Database.EnsureCreatedAsync(); // TODO: switch to Migrate() once migrations exist
    }

    public async Task DisposeAsync() => await _pg.DisposeAsync();

    /// <summary>
    /// Empties every table. Tests share one container for speed, but a sweep such as the expiry worker
    /// legitimately acts on every event in the database, so tests must not inherit each other's rows.
    /// </summary>
    public async Task ResetAsync()
    {
        await using var db = CreateDb();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE \"Events\", \"TicketTiers\", \"Reservations\", \"Payments\", \"Refunds\", \"WebhookEvents\", \"Tickets\", \"Users\", \"EventMembers\", \"EventImages\"");
    }

    /// <summary>A fresh context per call: each parallel request gets its own connection, like real HTTP requests.</summary>
    public GigGateDb CreateDb() =>
        new(new DbContextOptionsBuilder<GigGateDb>().UseNpgsql(ConnectionString).Options);
}

[CollectionDefinition("postgres")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;
