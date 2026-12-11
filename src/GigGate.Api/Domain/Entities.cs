namespace GigGate.Api.Domain;

public enum ReservationStatus { Active = 0, Paid = 1, Expired = 2 }

public sealed class Event
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Venue { get; set; } = "";
    public int Capacity { get; set; }
    public DateTimeOffset SalesStart { get; set; }
    public DateTimeOffset SalesEnd { get; set; }
    public bool IsPublished { get; set; }

    // Denormalised counters. Only ever changed by conditional UPDATE statements (see ADR 0001).
    public int Sold { get; set; }
    public int Held { get; set; }
}

public sealed class TicketTier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public string Name { get; set; } = "";
    public long PriceCents { get; set; }
    public int Allocation { get; set; }
    public bool IsActive { get; set; } = true;
    public int Sold { get; set; }
    public int Held { get; set; }
}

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
