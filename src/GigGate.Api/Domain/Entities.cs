namespace GigGate.Api.Domain;

public enum ReservationStatus { Active = 0, Paid = 1, Expired = 2, Cancelled = 3 }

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
    public string? CoverImageUrl { get; set; }
    public bool CoverImageRequired { get; set; }

    // Denormalised counters. Only ever changed by conditional UPDATE statements (see ADR 0001).
    public int Sold { get; set; }
    public int Held { get; set; }

    /// <summary>Sum of all tier allocations. Raised by a conditional UPDATE so tiers can never exceed capacity (FR-012).</summary>
    public int Allocated { get; set; }
}

/// <summary>Durable event cover image bytes stored in PostgreSQL.</summary>
public sealed class EventImage
{
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Roles belong to an event, not to a user: one person can organise Event A and scan doors at Event B.</summary>
public enum EventRole { Organiser = 0, DoorStaff = 1 }

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";          // stored trimmed and lower-case
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";   // never the password itself (NFR-006)
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class EventMember
{
    public Guid EventId { get; set; }
    public Guid UserId { get; set; }
    public EventRole Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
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
