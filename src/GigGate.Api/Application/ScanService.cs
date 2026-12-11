using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public enum ScanResult { Admitted, InvalidSignature, WrongEvent, NotFound, AlreadyAdmitted, Refunded }

/// <summary>UC-013 / UC-014. Door-staff membership for the event is checked by the endpoint before this runs.</summary>
public sealed class ScanService(GigGateDb db, QrTicketSigner signer)
{
    public async Task<ScanResult> ScanAsync(
        Guid selectedEventId, string? qrPayload, Guid staffId, DateTimeOffset now, CancellationToken ct = default)
    {
        if (!signer.TryVerify(qrPayload, out var ticketId, out var ticketEventId))
            return ScanResult.InvalidSignature;
        if (ticketEventId != selectedEventId)
            return ScanResult.WrongEvent;

        // The admission itself: one conditional UPDATE. Of any number of simultaneous scans,
        // exactly one sees rows-affected = 1. There is no read-then-write window to race through.
        var issued = (int)TicketStatus.Issued;
        var admitted = (int)TicketStatus.Admitted;
        var rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Tickets"
               SET "Status" = {admitted}, "AdmittedAt" = {now}, "AdmittedBy" = {staffId}
             WHERE "Id" = {ticketId} AND "EventId" = {selectedEventId} AND "Status" = {issued}
            """, ct);
        if (rows == 1) return ScanResult.Admitted;

        // Only to explain the refusal; the decision was already made atomically above.
        var status = await db.Tickets.AsNoTracking()
            .Where(t => t.Id == ticketId).Select(t => (TicketStatus?)t.Status).SingleOrDefaultAsync(ct);
        return status switch
        {
            null => ScanResult.NotFound,
            TicketStatus.Refunded => ScanResult.Refunded,
            _ => ScanResult.AlreadyAdmitted,
        };
    }
}
