namespace GigGate.Api.Domain;

public enum PaymentStatus
{
    Accepted = 0,
    Refunded = 1
}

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
