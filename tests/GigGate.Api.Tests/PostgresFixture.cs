using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace GigGate.Api.Tests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _pg.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _pg.StartAsync();
        await using var db = CreateDb();
        await db.Database.EnsureCreatedAsync(); // TODO: switch to Migrate() once migrations exist
    }

    public async ValueTask DisposeAsync() => await _pg.DisposeAsync();

    /// <summary>A fresh context per call: each parallel request gets its own connection, like real HTTP requests.</summary>
    public GigGateDb CreateDb() =>
        new(new DbContextOptionsBuilder<GigGateDb>().UseNpgsql(ConnectionString).Options);
}

[CollectionDefinition("postgres")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;
