using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GigGate.Api.Application;

public sealed record CreateEventRequest(
    string? Name, string? Description, string? Venue, int Capacity, string? SalesStart, string? SalesEnd);
public sealed record CreateTierRequest(string? Name, long PriceCents, int Allocation);
public sealed record AddMemberRequest(string? Email, string? Role);

public sealed record MemberView(Guid UserId, string DisplayName, string Email, string Role);
public sealed record MyEventView(Guid EventId, string Name, string Role, bool IsPublished, string SalesStart, string? CoverImageUrl);

/// <summary>UC-002, UC-003, UC-004, UC-016. Every method checks event-level permission itself, so no caller can forget to.</summary>
public sealed class EventService(GigGateDb db, EventAccess access, TimeProvider clock)
{
    private const string NotOrganiser = "Only an organiser of this event can do that.";

    public async Task<Result<Guid>> CreateAsync(Guid userId, CreateEventRequest req, CancellationToken ct = default)
    {
        var name = req.Name?.Trim();
        var venue = req.Venue?.Trim();
        var description = req.Description?.Trim() ?? "";

        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return Result<Guid>.Fail(FailureKind.Validation, "name is required (max 200 characters).");
        if (string.IsNullOrEmpty(venue) || venue.Length > 200)
            return Result<Guid>.Fail(FailureKind.Validation, "venue is required (max 200 characters).");
        if (description.Length > 4000)
            return Result<Guid>.Fail(FailureKind.Validation, "description is too long (max 4000 characters).");
        if (req.Capacity is < 1 or > 100_000)
            return Result<Guid>.Fail(FailureKind.Validation, "capacity must be between 1 and 100000.");
        if (!SaTime.TryParse(req.SalesStart, out var start) || !SaTime.TryParse(req.SalesEnd, out var end))
            return Result<Guid>.Fail(FailureKind.Validation,
                "salesStart and salesEnd must be valid date-times (read as South African time when no offset is given).");
        if (end <= start)
            return Result<Guid>.Fail(FailureKind.Validation, "salesEnd must be after salesStart.");

        var ev = new Event
        {
            Name = name, Description = description, Venue = venue, Capacity = req.Capacity,
            SalesStart = start, SalesEnd = end, IsPublished = false, CoverImageRequired = true, // new events are drafts and need artwork (FR-007)
        };
        db.Events.Add(ev);
        // The creator becomes an organiser in the same save: an event can never exist with nobody in charge.
        db.EventMembers.Add(new EventMember { EventId = ev.Id, UserId = userId, Role = EventRole.Organiser, CreatedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);

        return Result<Guid>.Success(ev.Id);
    }

    public async Task<Result<Guid>> AddTierAsync(Guid eventId, Guid userId, CreateTierRequest req, CancellationToken ct = default)
    {
        if (!await access.HasRoleAsync(eventId, userId, EventRole.Organiser, ct))
            return Result<Guid>.Fail(FailureKind.Forbidden, NotOrganiser);

        var name = req.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100)
            return Result<Guid>.Fail(FailureKind.Validation, "name is required (max 100 characters).");
        if (req.PriceCents is < 0 or > 100_000_000)
            return Result<Guid>.Fail(FailureKind.Validation, "priceCents must be a whole number of cents between 0 and 100000000.");
        if (req.Allocation < 1)
            return Result<Guid>.Fail(FailureKind.Validation, "allocation must be at least 1.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Claim the capacity first. Two organisers adding tiers at the same moment cannot both fit (FR-012, BR-002).
        var claimed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Events"
               SET "Allocated" = "Allocated" + {req.Allocation}
             WHERE "Id" = {eventId} AND "Allocated" + {req.Allocation} <= "Capacity"
            """, ct);
        if (claimed == 0)
        {
            await tx.RollbackAsync(ct);
            return Result<Guid>.Fail(FailureKind.Conflict, "Tier allocations would exceed the event capacity.");
        }

        // Prices are fixed once a tier exists, so a completed purchase can never be repriced (FR-014).
        var tier = new TicketTier { EventId = eventId, Name = name, PriceCents = req.PriceCents, Allocation = req.Allocation };
        db.TicketTiers.Add(tier);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Result<Guid>.Success(tier.Id);
    }

    public async Task<Result<bool>> PublishAsync(Guid eventId, Guid userId, CancellationToken ct = default)
    {
        if (!await access.HasRoleAsync(eventId, userId, EventRole.Organiser, ct))
            return Result<bool>.Fail(FailureKind.Forbidden, NotOrganiser);

        var imageState = await db.Events.AsNoTracking().Where(e => e.Id == eventId)
            .Select(e => new { e.CoverImageRequired, e.CoverImageUrl }).SingleOrDefaultAsync(ct);
        if (imageState is null)
            return Result<bool>.Fail(FailureKind.NotFound, "Event not found.");
        if (imageState.CoverImageRequired && string.IsNullOrWhiteSpace(imageState.CoverImageUrl))
            return Result<bool>.Fail(FailureKind.Validation, "Upload an event cover image before publishing.");

        if (!await db.TicketTiers.AnyAsync(t => t.EventId == eventId, ct))
            return Result<bool>.Fail(FailureKind.Validation, "Add at least one ticket tier before publishing.");

        // ExecuteUpdate touches only this column, so it cannot overwrite the inventory counters.
        await db.Events.Where(e => e.Id == eventId).ExecuteUpdateAsync(s => s.SetProperty(e => e.IsPublished, true), ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> AddMemberAsync(Guid eventId, Guid actingUserId, AddMemberRequest req, CancellationToken ct = default)
    {
        if (!await access.HasRoleAsync(eventId, actingUserId, EventRole.Organiser, ct))
            return Result<bool>.Fail(FailureKind.Forbidden, NotOrganiser);

        if (!TryParseRole(req.Role, out var role))
            return Result<bool>.Fail(FailureKind.Validation, "role must be 'Organiser' or 'DoorStaff'.");

        var email = req.Email?.Trim().ToLowerInvariant();
        var userId = string.IsNullOrEmpty(email)
            ? (Guid?)null
            : await db.Users.AsNoTracking().Where(u => u.Email == email).Select(u => (Guid?)u.Id).SingleOrDefaultAsync(ct);
        if (userId is null)
            return Result<bool>.Fail(FailureKind.NotFound, "No account has that email. They need to register first.");

        if (await db.EventMembers.AnyAsync(m => m.EventId == eventId && m.UserId == userId && m.Role == role, ct))
            return Result<bool>.Success(true); // already has the role: adding again is harmless

        try
        {
            db.EventMembers.Add(new EventMember { EventId = eventId, UserId = userId.Value, Role = role, CreatedAt = clock.GetUtcNow() });
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Someone added the same member a moment ago; the end state is what was asked for.
        }
        return Result<bool>.Success(true);
    }

    public async Task<Result<IReadOnlyList<MemberView>>> ListMembersAsync(Guid eventId, Guid userId, CancellationToken ct = default)
    {
        if (!await access.HasRoleAsync(eventId, userId, EventRole.Organiser, ct))
            return Result<IReadOnlyList<MemberView>>.Fail(FailureKind.Forbidden, NotOrganiser);

        var rows = await (
            from m in db.EventMembers.AsNoTracking()
            join u in db.Users.AsNoTracking() on m.UserId equals u.Id
            where m.EventId == eventId
            orderby u.DisplayName
            select new { u.Id, u.DisplayName, u.Email, m.Role }).ToListAsync(ct);

        IReadOnlyList<MemberView> members = rows.Select(r => new MemberView(r.Id, r.DisplayName, r.Email, r.Role.ToString())).ToList();
        return Result<IReadOnlyList<MemberView>>.Success(members);
    }

    /// <summary>The events this user works on, with their role, so a door-staff member can pick one (FR-042).</summary>
    public async Task<IReadOnlyList<MyEventView>> ListMineAsync(Guid userId, CancellationToken ct = default)
    {
        var rows = await (
            from m in db.EventMembers.AsNoTracking()
            join e in db.Events.AsNoTracking() on m.EventId equals e.Id
            where m.UserId == userId
            orderby e.SalesStart
            select new { e.Id, e.Name, m.Role, e.IsPublished, e.SalesStart, e.CoverImageUrl }).ToListAsync(ct);

        return rows.Select(r => new MyEventView(r.Id, r.Name, r.Role.ToString(), r.IsPublished, SaTime.Format(r.SalesStart), r.CoverImageUrl)).ToList();
    }

    private static bool TryParseRole(string? text, out EventRole role)
    {
        role = default;
        // Reject numeric text such as "1": only the role names are accepted.
        return !string.IsNullOrWhiteSpace(text) && !int.TryParse(text, out _)
            && Enum.TryParse(text, ignoreCase: true, out role) && Enum.IsDefined(role);
    }
}
