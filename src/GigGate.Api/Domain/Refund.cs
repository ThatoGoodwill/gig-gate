namespace GigGate.Api.Domain;

/// <summary>A refund record for a provider payment that must not result in ticket admission.</summary>
public sealed class Refund
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReservationId { get; set; }
    public string ProviderReference { get; set; } = "";
    public long AmountCents { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
