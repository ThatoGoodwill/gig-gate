using GigGate.MockPayments;

var builder = WebApplication.CreateBuilder(args);

var secret = builder.Configuration["Webhook:Secret"]
    ?? throw new InvalidOperationException("Missing required configuration value 'Webhook:Secret'.");

builder.Services.AddSingleton(new MockOptions(
    WebhookUrl: builder.Configuration["Webhook:Url"] ?? "http://localhost:8080/api/v1/webhooks/payments",
    Secret: secret,
    DefaultDelayMs: builder.Configuration.GetValue("Mock:DefaultDelayMs", 1000),
    DefaultDuplicates: builder.Configuration.GetValue("Mock:DefaultDuplicates", 0),
    DefaultOutOfOrder: builder.Configuration.GetValue("Mock:DefaultOutOfOrder", false)));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PaymentStore>();
builder.Services.AddSingleton<WebhookDispatcher>();
builder.Services.AddHttpClient("webhook", c => c.Timeout = TimeSpan.FromSeconds(10));

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapPost("/payments", (CreatePaymentRequest req, HttpContext http, WebhookDispatcher dispatcher) =>
{
    var errors = new Dictionary<string, string[]>();
    if (req.AmountCents <= 0) errors["amountCents"] = ["Must be greater than zero."];
    if (req.DelayMs is < 0 or > 60_000) errors["delayMs"] = ["Must be between 0 and 60000."];
    if (req.Duplicates is < 0 or > 10) errors["duplicates"] = ["Must be between 0 and 10."];
    if (req.Outcome is not (null or "succeed" or "decline")) errors["outcome"] = ["Must be 'succeed' or 'decline'."];
    if (errors.Count > 0) return Results.ValidationProblem(errors);

    var reference = dispatcher.Accept(req, http.Request.Headers["Idempotency-Key"].ToString());
    return Results.Accepted($"/payments/{reference}", new { providerReference = reference, status = "pending" });
});

app.MapGet("/payments/{reference}", (string reference, PaymentStore store) =>
    store.Find(reference) is { } p ? Results.Ok(p) : Results.NotFound());

app.Run();
