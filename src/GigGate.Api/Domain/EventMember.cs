namespace GigGate.Api.Domain;

/// <summary>Membership and role assignment for one user within one event.</summary>
public sealed class EventMember
{
    public Guid EventId { get; set; }
    public Guid UserId { get; set; }
    public EventRole Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
