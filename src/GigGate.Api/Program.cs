using System.Text;
using System.Text.Json.Serialization;
using GigGate.Api.Application;
using GigGate.Api.Endpoints;
using GigGate.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Secrets come from configuration / environment only, never from source control (NFR-009).
string Require(string key) => builder.Configuration[key]
    ?? throw new InvalidOperationException($"Missing required configuration value '{key}'.");

var jwt = new JwtSettings(
    Secret: Require("Jwt:Secret"),
    Issuer: builder.Configuration["Jwt:Issuer"] ?? "giggate-api",
    Audience: builder.Configuration["Jwt:Audience"] ?? "giggate-web",
    Lifetime: TimeSpan.FromHours(8));
if (Encoding.UTF8.GetByteCount(jwt.Secret) < 32)
    throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes long.");

builder.Services.AddDbContext<GigGateDb>(o => o.UseNpgsql(Require("ConnectionStrings:Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new WebhookSecret(Require("GigGate:WebhookSecret")));
builder.Services.AddSingleton(new QrSecret(Require("GigGate:QrSecret")));
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<QrTicketSigner>();
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<EventAccess>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<DiscoveryService>();
builder.Services.AddScoped<ReservationService>();
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<CustomerTicketService>();
builder.Services.AddScoped<CustomerTicketEmailService>();
builder.Services.AddScoped<TicketImageRenderer>();
builder.Services.AddScoped<PaymentWebhookService>();
builder.Services.AddScoped<ExpiryService>();
builder.Services.AddScoped<ScanService>();
builder.Services.AddHttpClient("payments", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["PaymentProvider:BaseUrl"] ?? "http://localhost:8081");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHostedService<ExpiryWorker>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep claim names as issued ("sub", not a long URI)
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = jwt.Issuer,
            ValidateAudience = true, ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddOpenApi();

// Every error, including bare 401/403/404 and unhandled exceptions, becomes application/problem+json with the correlation id.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.Items[CorrelationIdMiddleware.ItemKey]);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var database = scope.ServiceProvider.GetRequiredService<GigGateDb>().Database;
    // EnsureCreated preserves the existing local database. Additive IF NOT EXISTS statements
    // bring databases created before event artwork support up to the current model safely.
    database.EnsureCreated();
    await database.ExecuteSqlRawAsync("""ALTER TABLE "Events" ADD COLUMN IF NOT EXISTS "CoverImageUrl" character varying(500) NULL;""");
    await database.ExecuteSqlRawAsync("""ALTER TABLE "Events" ADD COLUMN IF NOT EXISTS "CoverImageRequired" boolean NOT NULL DEFAULT FALSE;""");
    // Additive schema update: EnsureCreated does not add tables to an existing database.
    await database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "EventImages" (
            "FileName" character varying(64) NOT NULL PRIMARY KEY,
            "ContentType" character varying(40) NOT NULL,
            "Data" bytea NOT NULL,
            "CreatedAt" timestamp with time zone NOT NULL
        );
        """);
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok" }));
app.MapAuth();
app.MapEvents();
app.MapReservations();
app.MapCheckout();
app.MapCustomerTickets();
app.MapScanning();

app.MapPost("/api/v1/webhooks/payments", async (
    HttpContext http, PaymentWebhookService webhooks, TimeProvider clock, CancellationToken ct) =>
{
    // The signature covers the exact bytes sent, so read the raw body, not a re-serialised object.
    using var buffer = new MemoryStream();
    await http.Request.Body.CopyToAsync(buffer, ct);

    var result = await webhooks.HandleAsync(
        buffer.ToArray(), http.Request.Headers["X-GigGate-Signature"].ToString(), clock.GetUtcNow(), ct);

    return result.Status switch
    {
        WebhookStatus.InvalidSignature => ApiResults.Problem(http, StatusCodes.Status401Unauthorized, "Invalid webhook signature"),
        WebhookStatus.InvalidPayload => ApiResults.Problem(http, StatusCodes.Status400BadRequest, "Invalid webhook payload"),
        // Duplicates are acknowledged with 200 so the provider stops retrying.
        _ => Results.Ok(new { status = result.Status.ToString().ToLowerInvariant(), outcome = result.Outcome }),
    };
});

// OpenAPI is served as JSON; Scalar provides the interactive API reference.
app.MapOpenApi();
app.MapScalarApiReference();

app.Run();

public partial class Program;
