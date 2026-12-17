namespace GigGate.Api.Domain;

/// <summary>
/// Event aggregate and event-level inventory counters.
/// Inventory counters are changed only through conditional database updates (ADR 0001).
/// </summary>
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
    public int Sold { get; set; }
    public int Held { get; set; }
    /// <summary>Sum of all tier allocations. Raised by a conditional UPDATE so tiers can never exceed capacity (FR-012).</summary>
    public int Allocated { get; set; }
}
