namespace GigGate.Api.Domain;

public enum PaymentStatus { Accepted = 0, Refunded = 1 }

/// <summary>One row per payment notification that carried money, accepted or refunded.</summary>
public sealed class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReservationId { get; set; }
    public string ProviderReference { get; set; } = "";
    public long AmountCents { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Refund
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReservationId { get; set; }
    public string ProviderReference { get; set; } = "";
    public long AmountCents { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Idempotency ledger: the provider's event id is the primary key (ADR 0002).</summary>
public sealed class WebhookEvent
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Outcome { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
}

public enum TicketStatus { Issued = 0, Admitted = 1, Refunded = 2 }

public sealed class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public Guid TierId { get; set; }
    public Guid ReservationId { get; set; }
    public Guid OwnerId { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.Issued;
    public DateTimeOffset? AdmittedAt { get; set; }
    public Guid? AdmittedBy { get; set; }
}
