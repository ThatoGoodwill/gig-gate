using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

/// <summary>
/// The single place that answers "may this user do this role's work at this event?" (FR-004, NFR-010, BR-010).
/// It reads the database every time rather than trusting anything in the token.
/// A user with no membership gets the same answer whether the event exists or not, so event ids cannot be probed.
/// </summary>
public sealed class EventAccess(GigGateDb db)
{
    public Task<bool> HasRoleAsync(Guid eventId, Guid userId, EventRole role, CancellationToken ct = default) =>
        db.EventMembers.AsNoTracking().AnyAsync(m => m.EventId == eventId && m.UserId == userId && m.Role == role, ct);
}
