using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace GigGate.Api.Tests;

/// <summary>Small helpers so the API tests read like the scenarios they prove.</summary>
public static class ApiTestClient
{
    public const string Password = "correct horse battery";

    /// <summary>Registers a user and returns a client that is signed in as them.</summary>
    public static async Task<HttpClient> SignedInAsync(GigGateApiFactory factory, string email, string name = "Test User")
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, displayName = name, password = Password });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("token").GetString());
        return client;
    }

    public static async Task<Guid> CreateEventAsync(
        HttpClient organiser, int capacity = 100, string start = "2026-12-20T18:00", string end = "2026-12-21T02:00")
    {
        var response = await organiser.PostAsJsonAsync("/api/v1/events", new
        {
            name = "Amapiano Sunday", description = "Live sets", venue = "Community Hall",
            capacity, salesStart = start, salesEnd = end,
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public static Task<HttpResponseMessage> AddTierAsync(HttpClient client, Guid eventId, int allocation, long priceCents = 15000) =>
        client.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers", new { name = "General", priceCents, allocation });
}
