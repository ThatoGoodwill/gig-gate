namespace GigGate.Api.Domain;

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
