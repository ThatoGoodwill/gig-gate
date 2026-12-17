namespace GigGate.Api.Domain;

/// <summary>Idempotency ledger: the provider's event id is the primary key (ADR 0002).</summary>
public sealed class WebhookEvent
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Outcome { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
}
