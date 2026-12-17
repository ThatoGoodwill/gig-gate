namespace GigGate.Api.Domain;

public enum ReservationStatus
{
    Active = 0,
    Paid = 1,
    Expired = 2,
    Cancelled = 3
}

/// <summary>A time-limited inventory hold created by a customer.</summary>
public sealed class Reservation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public Guid TierId { get; set; }
    public Guid CustomerId { get; set; }
    public int Quantity { get; set; }
    public long AmountCents { get; set; }
    public ReservationStatus Status { get; set; } = ReservationStatus.Active;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
