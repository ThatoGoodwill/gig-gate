using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Application;

namespace GigGate.Api.Tests;

/// <summary>Drives the real HTTP API the way a browser or the payment provider would.</summary>
public static class FlowClient
{
    /// <summary>Creates, prices and publishes an event through the API. The sales window surrounds <paramref name="now"/>.</summary>
    public static async Task<(Guid EventId, Guid TierId)> PublishedEventAsync(
        HttpClient organiser, DateTimeOffset now, int capacity, long priceCents = 2500)
    {
        var created = await organiser.PostAsJsonAsync("/api/v1/events", new
        {
            name = "GigGate Hard Problem Night",
            description = "Integration test event",
            venue = "Community Hall",
            capacity,
            salesStart = now.AddHours(-1).ToString("O"),
            salesEnd = now.AddHours(3).ToString("O"),
        });
        created.EnsureSuccessStatusCode();
        var eventId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // Publishing now requires an event cover. Supply a tiny valid PNG for integration scenarios.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/l2sAAAAASUVORK5CYII=");
        using var image = new ByteArrayContent(png);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent();
        form.Add(image, "file", "test-cover.png");
        var upload = await organiser.PostAsync($"/api/v1/events/{eventId}/image", form);
        upload.EnsureSuccessStatusCode();

        var tier = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers",
            new { name = "General", priceCents, allocation = capacity });
        tier.EnsureSuccessStatusCode();
        var tierId = (await tier.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        (await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null)).EnsureSuccessStatusCode();
        return (eventId, tierId);
    }

    public static Task<HttpResponseMessage> ReserveAsync(HttpClient customer, Guid eventId, Guid tierId, int quantity) =>
        customer.PostAsJsonAsync($"/api/v1/events/{eventId}/reservations", new { tierId, quantity });

    public static async Task<(Guid ReservationId, long AmountCents)> ReserveOkAsync(
        HttpClient customer, Guid eventId, Guid tierId, int quantity)
    {
        var response = await ReserveAsync(customer, eventId, tierId, quantity);
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("reservationId").GetGuid(), body.GetProperty("amountCents").GetInt64());
    }

    /// <summary>Posts a webhook exactly as the provider would: raw JSON bytes plus a signature header over those bytes.</summary>
    public static async Task<HttpResponseMessage> SendWebhookAsync(
        HttpClient client, DateTimeOffset signedAt, byte[] body, string secret = Seed.WebhookSecretValue)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/payments")
        {
            Content = new ByteArrayContent(body),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-GigGate-Signature", WebhookSignature.Header(secret, signedAt, body));
        return await client.SendAsync(request);
    }

    public static async Task<List<(Guid TicketId, string Qr)>> TicketsAsync(HttpClient customer)
    {
        var json = await customer.GetFromJsonAsync<JsonElement>("/api/v1/me/tickets");
        return json.EnumerateArray()
            .Select(t => (t.GetProperty("ticketId").GetGuid(), t.GetProperty("qrPayload").GetString()!))
            .ToList();
    }

    public static async Task AddDoorStaffAsync(HttpClient organiser, Guid eventId, string email)
    {
        var response = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/members", new { email, role = "DoorStaff" });
        Assert.Equal(System.Net.HttpStatusCode.NoContent, response.StatusCode);
    }

    public static async Task<Guid> UserIdAsync(HttpClient organiser, Guid eventId, string email)
    {
        var members = await organiser.GetFromJsonAsync<JsonElement>($"/api/v1/events/{eventId}/members");
        return members.EnumerateArray().Single(m => m.GetProperty("email").GetString() == email).GetProperty("userId").GetGuid();
    }

    /// <summary>
    /// Starts <paramref name="count"/> operations at the same instant: every one is parked behind a gate,
    /// then all are released together on separate threads. This is what "simultaneous" means in the tests.
    /// </summary>
    public static async Task<T[]> RaceAsync<T>(int count, Func<int, Task<T>> operation)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, count).Select(async i =>
        {
            await gate.Task;
            return await operation(i);
        }).ToArray();

        gate.SetResult();
        return await Task.WhenAll(tasks);
    }

    /// <summary>Every refusal must be application/problem+json carrying a correlation id.</summary>
    public static async Task AssertProblemAsync(HttpResponseMessage response, string? expectedTitle = null)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("correlationId").GetString()));
        if (expectedTitle is not null) Assert.Equal(expectedTitle, body.GetProperty("title").GetString());
    }

    public static async Task WaitForAsync(Func<Task<bool>> condition, string description, int seconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition()) return;
            await Task.Delay(100);
        }
        Assert.Fail($"Timed out after {seconds}s waiting for: {description}");
    }
}
