using System.Net;
using System.Net.Http.Json;

namespace GigGate.Api.Tests;

/// <summary>
/// The "email my ticket" endpoint, through real HTTP and a real PostgreSQL. No SMTP server is involved:
/// these prove who may ask, what is validated and what happens when email is not configured.
/// </summary>
[Collection("postgres")]
public sealed class TicketEmailEndpointTests(PostgresFixture pg) : IAsyncLifetime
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

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    /// <summary>A customer who has really paid for one ticket (reserve, then the signed provider webhook).</summary>
    private async Task<(HttpClient Customer, Guid TicketId)> CustomerWithTicketAsync(string customerEmail)
    {
        var organiser = await ApiTestClient.SignedInAsync(_factory, $"organiser-{Guid.NewGuid():N}@example.com");
        var customer = await ApiTestClient.SignedInAsync(_factory, customerEmail);
        var (eventId, tierId) = await FlowClient.PublishedEventAsync(organiser, Now, capacity: 5);
        var (reservationId, amount) = await FlowClient.ReserveOkAsync(customer, eventId, tierId, quantity: 1);

        var body = Hooks.Body($"evt_{Guid.NewGuid():N}", "payment.succeeded", reservationId, $"pay_{Guid.NewGuid():N}", amount);
        var paid = await FlowClient.SendWebhookAsync(_factory.CreateClient(), Now, body);
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);

        var tickets = await FlowClient.TicketsAsync(customer);
        return (customer, Assert.Single(tickets).TicketId);
    }

    [Fact]
    public async Task Emailing_a_ticket_requires_sign_in()
    {
        var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync(
            $"/api/v1/me/tickets/{Guid.NewGuid()}/email", new { email = "friend@example.com" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_invalid_recipient_address_is_rejected_as_problem_json()
    {
        var (customer, ticketId) = await CustomerWithTicketAsync("buyer@example.com");

        var response = await customer.PostAsJsonAsync($"/api/v1/me/tickets/{ticketId}/email", new { email = "not-an-email" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await FlowClient.AssertProblemAsync(response, "Enter a valid email address");
    }

    [Fact]
    public async Task A_customer_cannot_email_someone_elses_ticket()
    {
        var (_, ticketId) = await CustomerWithTicketAsync("owner@example.com");
        var stranger = await ApiTestClient.SignedInAsync(_factory, "stranger@example.com");

        var response = await stranger.PostAsJsonAsync($"/api/v1/me/tickets/{ticketId}/email", new { email = "friend@example.com" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); // same answer as a ticket that does not exist
        await FlowClient.AssertProblemAsync(response, "Ticket not found");
    }

    [Fact]
    public async Task Without_email_configuration_the_owner_gets_a_clear_503_and_no_ticket_data_leaks()
    {
        var (customer, ticketId) = await CustomerWithTicketAsync("buyer2@example.com");

        var response = await customer.PostAsJsonAsync($"/api/v1/me/tickets/{ticketId}/email", new { email = "friend@example.com" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await FlowClient.AssertProblemAsync(response, "Email delivery is not available right now");
    }
}
