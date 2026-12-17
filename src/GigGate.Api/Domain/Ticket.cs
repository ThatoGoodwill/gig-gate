namespace GigGate.Api.Domain;

public enum TicketStatus
{
    Issued = 0,
    Admitted = 1,
    Refunded = 2
}

/// <summary>A single admission entitlement issued after an accepted payment.</summary>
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
