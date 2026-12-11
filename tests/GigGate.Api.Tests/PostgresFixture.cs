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

    /// <summary>A fresh context per call: each parallel request gets its own connection, like real HTTP requests.</summary>
    public GigGateDb CreateDb() =>
        new(new DbContextOptionsBuilder<GigGateDb>().UseNpgsql(ConnectionString).Options);
}

[CollectionDefinition("postgres")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>;
