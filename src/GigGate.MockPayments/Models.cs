namespace GigGate.MockPayments;

/// <summary>What GigGate sends to start a payment. Everything except the first two fields tunes the simulation.</summary>
public sealed record CreatePaymentRequest(
    Guid ReservationId,
    long AmountCents,
    string? Outcome = null,    // "succeed" (default) or "decline"
    int? DelayMs = null,       // how long before webhooks are sent
    int? Duplicates = null,    // extra copies of every webhook, delivered at the same moment
    bool? OutOfOrder = null);  // also send a stale payment.failed AFTER payment.succeeded

/// <summary>The JSON body of a webhook. Property names are camelCase on the wire.</summary>
public sealed record WebhookBody(string Id, string Type, Guid ReservationId, string ProviderReference, long AmountCents);

public sealed record MockOptions(
    string WebhookUrl, string Secret, int DefaultDelayMs, int DefaultDuplicates, bool DefaultOutOfOrder);

public sealed record PaymentRecord(string ProviderReference, Guid ReservationId, long AmountCents, string Status);
