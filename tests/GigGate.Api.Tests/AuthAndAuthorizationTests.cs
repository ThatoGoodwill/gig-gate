using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Application;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class AuthAndAuthorizationTests(PostgresFixture pg) : IAsyncLifetime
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

    private Task<HttpClient> SignedIn(string email, string name = "Test User") => ApiTestClient.SignedInAsync(_factory, email, name);

    // ---- accounts (FR-001, NFR-006) -------------------------------------------------------------

    [Fact]
    public async Task A_user_can_register_then_sign_in_and_a_wrong_password_is_refused()
    {
        await SignedIn("thato@example.com");
        var anonymous = _factory.CreateClient();

        var good = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email = "THATO@example.com ", password = ApiTestClient.Password });
        var bad = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email = "thato@example.com", password = "wrong password!" });
        var unknown = await anonymous.PostAsJsonAsync("/api/v1/auth/login", new { email = "nobody@example.com", password = ApiTestClient.Password });

        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
    }

    [Fact]
    public async Task Passwords_are_stored_as_salted_hashes_never_as_text()
    {
        await SignedIn("hash@example.com");

        await using var db = pg.CreateDb();
        var stored = await db.Users.AsNoTracking().Select(u => u.PasswordHash).SingleAsync();

        Assert.DoesNotContain(ApiTestClient.Password, stored);
        Assert.StartsWith("v1.", stored);
    }

    [Fact]
    public async Task Registering_the_same_email_twice_conflicts_and_weak_input_is_rejected()
    {
        await SignedIn("dup@example.com");
        var anonymous = _factory.CreateClient();

        var duplicate = await anonymous.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "Dup@Example.com", displayName = "Again", password = ApiTestClient.Password });
        var shortPassword = await anonymous.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "new@example.com", displayName = "New", password = "short" });
        var badEmail = await anonymous.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "not-an-email", displayName = "New", password = ApiTestClient.Password });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, shortPassword.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
    }

    // ---- AC-005: event-level authorisation -------------------------------------------------------

    [Fact]
    public async Task AC005_An_unauthorised_member_cannot_perform_restricted_operations()
    {
        var organiser = await SignedIn("organiser@example.com");
        var stranger = await SignedIn("stranger@example.com");
        var doorStaff = await SignedIn("door@example.com");
        var anonymous = _factory.CreateClient();

        var eventId = await ApiTestClient.CreateEventAsync(organiser);
        Assert.Equal(HttpStatusCode.Created, (await ApiTestClient.AddTierAsync(organiser, eventId, 50)).StatusCode);
        var addDoor = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/members", new { email = "door@example.com", role = "DoorStaff" });
        Assert.Equal(HttpStatusCode.NoContent, addDoor.StatusCode);

        foreach (var (who, client) in new[] { ("a stranger", stranger), ("door staff", doorStaff) })
        {
            Assert.True(HttpStatusCode.Forbidden == (await ApiTestClient.AddTierAsync(client, eventId, 10)).StatusCode, $"{who} added a tier");
            Assert.True(HttpStatusCode.Forbidden == (await client.PostAsync($"/api/v1/events/{eventId}/publish", null)).StatusCode, $"{who} published");
            Assert.True(HttpStatusCode.Forbidden == (await client.GetAsync($"/api/v1/events/{eventId}/members")).StatusCode, $"{who} listed members");
            Assert.True(HttpStatusCode.Forbidden == (await client.PostAsJsonAsync($"/api/v1/events/{eventId}/members",
                new { email = "stranger@example.com", role = "Organiser" })).StatusCode, $"{who} granted a role");
        }

        // Not signed in at all.
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiTestClient.AddTierAsync(anonymous, eventId, 10)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me/events")).StatusCode);

        // The refused attempts changed nothing: still just the organiser's one tier, and the event is still a draft.
        await using var db = pg.CreateDb();
        Assert.Equal(1, await db.TicketTiers.CountAsync(t => t.EventId == eventId));
        Assert.False((await db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId)).IsPublished);
    }

    [Fact]
    public async Task Roles_belong_to_an_event_so_one_person_can_organise_one_event_and_work_the_door_at_another()
    {
        var alice = await SignedIn("alice@example.com", "Alice");
        var bob = await SignedIn("bob@example.com", "Bob");

        var eventA = await ApiTestClient.CreateEventAsync(alice);   // Alice organises A
        var eventB = await ApiTestClient.CreateEventAsync(bob);     // Bob organises B
        await bob.PostAsJsonAsync($"/api/v1/events/{eventB}/members", new { email = "alice@example.com", role = "DoorStaff" });

        Assert.Equal(HttpStatusCode.Created, (await ApiTestClient.AddTierAsync(alice, eventA, 10)).StatusCode); // organiser at A
        Assert.Equal(HttpStatusCode.Forbidden, (await ApiTestClient.AddTierAsync(alice, eventB, 10)).StatusCode); // only door staff at B

        var mine = await alice.GetFromJsonAsync<JsonElement>("/api/v1/me/events");
        var roles = mine.EnumerateArray().ToDictionary(e => e.GetProperty("eventId").GetGuid(), e => e.GetProperty("role").GetString());
        Assert.Equal("Organiser", roles[eventA]);
        Assert.Equal("DoorStaff", roles[eventB]);
    }

    [Fact]
    public async Task Adding_a_member_needs_a_real_account_and_a_valid_role()
    {
        var organiser = await SignedIn("org@example.com");
        var eventId = await ApiTestClient.CreateEventAsync(organiser);

        var noAccount = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/members", new { email = "ghost@example.com", role = "DoorStaff" });
        await SignedIn("real@example.com");
        var badRole = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/members", new { email = "real@example.com", role = "Admin" });
        var numericRole = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/members", new { email = "real@example.com", role = "1" });

        Assert.Equal(HttpStatusCode.NotFound, noAccount.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, numericRole.StatusCode);
    }

    // ---- ticket tiers (FR-010 to FR-014) ---------------------------------------------------------

    [Fact]
    public async Task Ticket_tier_allocations_cannot_exceed_event_capacity()
    {
        var organiser = await SignedIn("tiers@example.com");
        var eventId = await ApiTestClient.CreateEventAsync(organiser, capacity: 100);

        Assert.Equal(HttpStatusCode.Created, (await ApiTestClient.AddTierAsync(organiser, eventId, 60)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ApiTestClient.AddTierAsync(organiser, eventId, 50)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await ApiTestClient.AddTierAsync(organiser, eventId, 40)).StatusCode);

        await using var db = pg.CreateDb();
        Assert.Equal(2, await db.TicketTiers.CountAsync(t => t.EventId == eventId));
        Assert.Equal(100, (await db.Events.SingleAsync(e => e.Id == eventId)).Allocated);
        Assert.Equal(100, await db.TicketTiers.Where(t => t.EventId == eventId).SumAsync(t => t.Allocation));
    }

    [Fact]
    public async Task Concurrent_tier_creations_cannot_overallocate_event_capacity()
    {
        var organiser = await SignedIn("race@example.com");
        var eventId = await ApiTestClient.CreateEventAsync(organiser, capacity: 100);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => ApiTestClient.AddTierAsync(organiser, eventId, 20)));

        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        await using var db = pg.CreateDb();
        Assert.Equal(5, await db.TicketTiers.CountAsync(t => t.EventId == eventId));
        Assert.Equal(100, (await db.Events.SingleAsync(e => e.Id == eventId)).Allocated);
    }

    [Fact]
    public async Task Tier_input_is_validated()
    {
        var organiser = await SignedIn("validate@example.com");
        var eventId = await ApiTestClient.CreateEventAsync(organiser);

        var noName = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers", new { name = " ", priceCents = 100 });
        var negativePrice = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers", new { name = "VIP", priceCents = -1 });
        var missingAllocation = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers", new { name = "VIP", priceCents = 100 });
        var validTier = await organiser.PostAsJsonAsync($"/api/v1/events/{eventId}/tiers", new { name = "VIP", priceCents = 100, allocation = 10 });

        Assert.Equal(HttpStatusCode.BadRequest, noName.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, negativePrice.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingAllocation.StatusCode);
        Assert.Equal(HttpStatusCode.Created, validTier.StatusCode);
    }

    // ---- publishing and public discovery (FR-007, FR-015, FR-016) ----------------------------------

    [Fact]
    public async Task A_draft_is_invisible_to_the_public_until_it_is_published_with_a_tier()
    {
        var organiser = await SignedIn("publish@example.com");
        var anonymous = _factory.CreateClient();
        var eventId = await ApiTestClient.CreateEventAsync(organiser, capacity: 100);

        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/v1/events/{eventId}")).StatusCode);
        Assert.Equal(0, (await anonymous.GetFromJsonAsync<JsonElement>("/api/v1/events")).GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null)).StatusCode); // no tier yet

        await ApiTestClient.AddTierAsync(organiser, eventId, 80, priceCents: 25000);
        Assert.Equal(HttpStatusCode.NoContent, (await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null)).StatusCode);

        Assert.Equal(1, (await anonymous.GetFromJsonAsync<JsonElement>("/api/v1/events")).GetArrayLength());
        var detail = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/events/{eventId}");
        var tier = detail.GetProperty("tiers")[0];
        Assert.Equal(25000, tier.GetProperty("priceCents").GetInt64());
        Assert.Equal(80, tier.GetProperty("available").GetInt32());
    }

    [Fact]
    public async Task A_new_event_cannot_be_published_until_its_cover_image_is_uploaded()
    {
        var organiser = await SignedIn("cover-required@example.com");
        var created = await organiser.PostAsJsonAsync("/api/v1/events", new
        {
            name = "Cover Required", description = "Artwork test", venue = "Community Hall", capacity = 50,
            salesStart = "2026-12-20T18:00", salesEnd = "2026-12-21T02:00",
        });
        created.EnsureSuccessStatusCode();
        var eventId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await ApiTestClient.AddTierAsync(organiser, eventId, 50)).StatusCode);

        var withoutImage = await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, withoutImage.StatusCode);

        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/l2sAAAAASUVORK5CYII=");
        using var image = new ByteArrayContent(png);
        image.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        using var form = new MultipartFormDataContent();
        form.Add(image, "file", "cover.png");
        var uploaded = await organiser.PostAsync($"/api/v1/events/{eventId}/image", form);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null)).StatusCode);
        var detail = await _factory.CreateClient().GetFromJsonAsync<JsonElement>($"/api/v1/events/{eventId}");
        var coverUrl = detail.GetProperty("coverImageUrl").GetString()!;
        Assert.Contains("/api/event-images/", coverUrl);
        var imagePath = coverUrl.Replace("/api/event-images/", "/api/v1/event-images/", StringComparison.Ordinal);
        using var imageResponse = await _factory.CreateClient().GetAsync(imagePath);
        Assert.Equal(HttpStatusCode.OK, imageResponse.StatusCode);
        Assert.Equal("image/png", imageResponse.Content.Headers.ContentType?.MediaType);
    }

    // ---- South African time (FR-009, NFR-025, BR-012) ----------------------------------------------

    [Fact]
    public async Task Sales_times_without_an_offset_are_read_as_South_African_time_and_shown_back_that_way()
    {
        var organiser = await SignedIn("time@example.com");
        var anonymous = _factory.CreateClient();
        var eventId = await ApiTestClient.CreateEventAsync(organiser, start: "2026-12-20T18:00", end: "2026-12-21T02:00");
        await ApiTestClient.AddTierAsync(organiser, eventId, 10);
        await organiser.PostAsync($"/api/v1/events/{eventId}/publish", null);

        var detail = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/events/{eventId}");

        Assert.Equal("2026-12-20T18:00:00+02:00", detail.GetProperty("salesStart").GetString());
        await using var db = pg.CreateDb();
        var stored = await db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => e.SalesStart).SingleAsync();
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 16, 0, 0, TimeSpan.Zero), stored); // stored as UTC
    }

    [Fact]
    public void SaTime_reads_offsets_and_zulu_correctly_and_rejects_nonsense()
    {
        Assert.True(SaTime.TryParse("2026-12-20T18:00:00+02:00", out var withOffset));
        Assert.True(SaTime.TryParse("2026-12-20T16:00:00Z", out var zulu));
        Assert.True(SaTime.TryParse("2026-12-20T18:00", out var bare));
        Assert.Equal(withOffset, zulu);
        Assert.Equal(withOffset, bare);
        Assert.False(SaTime.TryParse("next friday", out _));
        Assert.False(SaTime.TryParse(null, out _));
    }

    [Fact]
    public async Task Event_input_is_validated()
    {
        var organiser = await SignedIn("evvalidate@example.com");

        async Task<HttpStatusCode> Create(object body) => (await organiser.PostAsJsonAsync("/api/v1/events", body)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { name = "", venue = "V", capacity = 10, salesStart = "2026-12-20T18:00", salesEnd = "2026-12-21T02:00" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { name = "N", venue = "V", capacity = 0, salesStart = "2026-12-20T18:00", salesEnd = "2026-12-21T02:00" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { name = "N", venue = "V", capacity = 10, salesStart = "2026-12-21T18:00", salesEnd = "2026-12-20T02:00" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { name = "N", venue = "V", capacity = 10, salesStart = "soon", salesEnd = "later" }));
    }

    // ---- errors: problem+json with a correlation id (constraint 5) ----------------------------------

    [Fact]
    public async Task Errors_are_problem_json_carrying_the_callers_correlation_id()
    {
        var anonymous = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/events");
        request.Headers.Add("X-Correlation-Id", "trace-abc-123");

        var response = await anonymous.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("trace-abc-123", response.Headers.GetValues("X-Correlation-Id").Single());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("trace-abc-123", body.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task A_missing_or_unsafe_correlation_id_is_replaced_with_a_generated_one()
    {
        var client = _factory.CreateClient();

        var generated = await client.GetAsync($"/api/v1/events/{Guid.NewGuid()}");
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/events/{Guid.NewGuid()}");
        request.Headers.Add("X-Correlation-Id", "bad id with spaces <script>");
        var replaced = await client.SendAsync(request);

        var first = generated.Headers.GetValues("X-Correlation-Id").Single();
        var second = replaced.Headers.GetValues("X-Correlation-Id").Single();
        Assert.False(string.IsNullOrWhiteSpace(first));
        Assert.DoesNotContain(' ', second);
        Assert.NotEqual("bad id with spaces <script>", second);
        Assert.Equal("application/problem+json", generated.Content.Headers.ContentType?.MediaType);
    }
}
