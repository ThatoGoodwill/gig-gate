using GigGate.Api.Application;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Secrets come from configuration / environment only, never from source control (NFR-009).
string Require(string key) => builder.Configuration[key]
    ?? throw new InvalidOperationException($"Missing required configuration value '{key}'.");

builder.Services.AddDbContext<GigGateDb>(o => o.UseNpgsql(Require("ConnectionStrings:Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new WebhookSecret(Require("GigGate:WebhookSecret")));
builder.Services.AddSingleton(new QrSecret(Require("GigGate:QrSecret")));
builder.Services.AddSingleton<QrTicketSigner>();
builder.Services.AddScoped<ReservationService>();
builder.Services.AddScoped<PaymentWebhookService>();
builder.Services.AddScoped<ExpiryService>();
builder.Services.AddScoped<ScanService>();
builder.Services.AddHostedService<ExpiryWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    // TODO: replace with migrations once the model settles.
    scope.ServiceProvider.GetRequiredService<GigGateDb>().Database.EnsureCreated();
}

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok" }));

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
        WebhookStatus.InvalidSignature => Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid webhook signature"),
        WebhookStatus.InvalidPayload => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid webhook payload"),
        // Duplicates are acknowledged with 200 so the provider stops retrying.
        _ => Results.Ok(new { status = result.Status.ToString().ToLowerInvariant(), outcome = result.Outcome }),
    };
});

app.Run();

public partial class Program;
