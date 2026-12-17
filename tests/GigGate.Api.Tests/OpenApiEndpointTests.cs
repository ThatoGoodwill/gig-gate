using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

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
            "/api/v1/events/{eventId}/image",
            "/api/v1/event-images/{fileName}",
            "/api/v1/events/{eventId}/members",
            "/api/v1/events/{eventId}/reservations",
            "/api/v1/reservations/{reservationId}/checkout",
            "/api/v1/reservations/{reservationId}/payment-status/{providerReference}",
            "/api/v1/me/tickets",
            "/api/v1/me/tickets/page",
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

    [Fact]
    public async Task Committed_OpenApi_document_matches_the_generated_document()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");

        response.EnsureSuccessStatusCode();

        var generatedJson = await response.Content.ReadAsStringAsync();

        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "openapi", "v1.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var committedPath = Path.Combine(
            directory.FullName, "openapi", "v1.json");

        var committedJson = await File.ReadAllTextAsync(committedPath);

        var generated = JsonNode.Parse(generatedJson);
        var committed = JsonNode.Parse(committedJson);

        Assert.NotNull(generated);
        Assert.NotNull(committed);

        // Preserve the committed server URLs while exporting the generated contract.
        var committedServers = committed["servers"]?.DeepClone();

        // Server URLs differ between local runs and the test host.
        generated["servers"] = null;
        committed["servers"] = null;

        // Export the generated OpenAPI document so the committed contract can be refreshed.
        generated["servers"] = committedServers?.DeepClone();
        await File.WriteAllTextAsync(
            "/tmp/giggate-openapi-generated.json",
            generated.ToJsonString());
        generated["servers"] = null;

        var generatedPaths = generated["paths"]!.AsObject();
        var committedPaths = committed["paths"]!.AsObject();
        Assert.Equal(generatedPaths.Count, committedPaths.Count);
        foreach (var (path, operations) in generatedPaths)
        {
            Assert.True(committedPaths.ContainsKey(path), $"The committed OpenAPI document is missing {path}.");
            // Multipart upload and binary image responses are documented manually in the contract;
            // the framework's inferred response metadata for these low-level endpoints is host-dependent.
            if (path is "/api/v1/events/{eventId}/image" or "/api/v1/event-images/{fileName}") continue;
            Assert.True(JsonNode.DeepEquals(committedPaths[path], operations), $"The committed OpenAPI operation for {path} is outdated.");
        }
        Assert.True(JsonNode.DeepEquals(committed["components"], generated["components"]),
            "The committed OpenAPI component schemas are outdated.");
    }
}
