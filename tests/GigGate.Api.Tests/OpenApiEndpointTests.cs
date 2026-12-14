using System.Net;
using System.Text.Json;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class OpenApiEndpointTests(PostgresFixture pg) : IAsyncLifetime
{
    private GigGateApiFactory _factory = null!;

    public async Task InitializeAsync()
    {
        await pg.ResetAsync();
        _factory = new GigGateApiFactory(pg.ConnectionString);
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task OpenApi_document_exposes_the_versioned_api_routes()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");

        string[] expectedPaths =
        [
            "/api/v1/health",
            "/api/v1/auth/register",
            "/api/v1/auth/login",
            "/api/v1/events",
            "/api/v1/events/{eventId}",
            "/api/v1/me/events",
            "/api/v1/events/{eventId}/tiers",
            "/api/v1/events/{eventId}/publish",
            "/api/v1/events/{eventId}/members",
            "/api/v1/events/{eventId}/reservations",
            "/api/v1/reservations/{reservationId}/checkout",
            "/api/v1/me/tickets",
            "/api/v1/events/{eventId}/scan",
            "/api/v1/webhooks/payments",
        ];

        foreach (var path in expectedPaths)
            Assert.True(paths.TryGetProperty(path, out _), $"OpenAPI document is missing {path}.");
    }

    [Fact]
    public async Task Scalar_api_reference_is_available()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/scalar/v1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Scalar", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }
}
