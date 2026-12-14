using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GigGate.MockPayments;

public sealed class PaymentStore
{
    private readonly ConcurrentDictionary<string, PaymentRecord> _payments = new();

    private readonly ConcurrentDictionary<string, string> _idempotency = new(StringComparer.Ordinal);
    public void Save(PaymentRecord record) => _payments[record.ProviderReference] = record;
    public PaymentRecord? Find(string reference) => _payments.GetValueOrDefault(reference);
    public string? FindByIdempotencyKey(string key) => _idempotency.GetValueOrDefault(key);
    public void SaveIdempotencyKey(string key, string reference) => _idempotency[key] = reference;
}

/// <summary>
/// Plays the part of a payment provider: accepts a payment, waits, then calls the webhook endpoint,
/// optionally duplicating or misordering notifications so the API has to cope (FR-028 to FR-030).
/// </summary>
public sealed class WebhookDispatcher(
    IHttpClientFactory httpClients,
    MockOptions options,
    TimeProvider clock,
    PaymentStore store,
    IHostApplicationLifetime lifetime,
    ILogger<WebhookDispatcher> log)
{
    private const int MaxAttempts = 4;
    private readonly object _acceptLock = new();

    /// <summary>Event ids are derived from the payment, so every duplicate carries the same id (as real providers do).</summary>
    public static IReadOnlyList<WebhookBody> Plan(string reference, CreatePaymentRequest req, bool outOfOrder)
    {
        WebhookBody Event(string type) =>
            new($"evt_{reference}_{type.Replace('.', '_')}", type, req.ReservationId, reference, req.AmountCents);

        if (string.Equals(req.Outcome, "decline", StringComparison.OrdinalIgnoreCase))
            return [Event("payment.failed")];

        // A stale failure arriving after success is the classic out-of-order case.
        return outOfOrder
            ? [Event("payment.succeeded"), Event("payment.failed")]
            : [Event("payment.succeeded")];
    }

    public string Accept(CreatePaymentRequest req, string? idempotencyKey)
    {
        // The mock provider keeps the reservation's first payment reference stable across client retries.
        lock (_acceptLock)
        {
            if (!string.IsNullOrWhiteSpace(idempotencyKey)
                && store.FindByIdempotencyKey(idempotencyKey) is { } existing)
                return existing;

        var reference = "pay_" + Guid.NewGuid().ToString("N")[..16];
        var delayMs = req.DelayMs ?? options.DefaultDelayMs;
        var duplicates = req.Duplicates ?? options.DefaultDuplicates;
        var outOfOrder = req.OutOfOrder ?? options.DefaultOutOfOrder;
        var declined = string.Equals(req.Outcome, "decline", StringComparison.OrdinalIgnoreCase);

        store.Save(new PaymentRecord(reference, req.ReservationId, req.AmountCents, "pending"));
        if (!string.IsNullOrWhiteSpace(idempotencyKey)) store.SaveIdempotencyKey(idempotencyKey, reference);
        var events = Plan(reference, req, outOfOrder);

        // Fire and forget on purpose: the caller gets 202 immediately, the webhook follows later.
        _ = Task.Run(() => DeliverAsync(reference, declined, events, delayMs, duplicates, lifetime.ApplicationStopping));
        return reference;
        }
    }

    private async Task DeliverAsync(
        string reference, bool declined, IReadOnlyList<WebhookBody> events, int delayMs, int duplicates, CancellationToken ct)
    {
        try
        {
            if (delayMs > 0) await Task.Delay(delayMs, ct);

            foreach (var evt in events)
            {
                // Duplicates are sent concurrently: the hardest case for the receiver's idempotency.
                await Task.WhenAll(Enumerable.Range(0, 1 + duplicates).Select(_ => SendWithRetryAsync(evt, ct)));
            }

            var record = store.Find(reference);
            if (record is not null)
                store.Save(record with { Status = declined ? "failed" : "succeeded" });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            log.LogError(ex, "Webhook delivery for {Reference} gave up", reference); // ids only, no personal data
        }
    }

    private async Task SendWithRetryAsync(WebhookBody evt, CancellationToken ct)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(evt, JsonSerializerOptions.Web);
        var client = httpClients.CreateClient("webhook");

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            // Re-signed on every attempt, because the timestamp is part of the signature.
            using var request = new HttpRequestMessage(HttpMethod.Post, options.WebhookUrl)
            {
                Content = new ByteArrayContent(body),
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.Add("X-GigGate-Signature", MockSigner.Header(options.Secret, clock.GetUtcNow(), body));

            try
            {
                using var response = await client.SendAsync(request, ct);
                log.LogInformation("Webhook {EventId} attempt {Attempt} -> {Status}", evt.Id, attempt, (int)response.StatusCode);
                if (response.IsSuccessStatusCode) return;
            }
            catch (HttpRequestException ex)
            {
                log.LogWarning("Webhook {EventId} attempt {Attempt} failed: {Reason}", evt.Id, attempt, ex.Message);
            }

            if (attempt < MaxAttempts) await Task.Delay(TimeSpan.FromMilliseconds(200 * Math.Pow(2, attempt - 1)), ct);
        }

        log.LogError("Webhook {EventId} was not accepted after {Attempts} attempts", evt.Id, MaxAttempts);
    }
}
