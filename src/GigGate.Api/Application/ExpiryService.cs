using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

/// <summary>UC-010. Safe to run on several instances at once: each reservation is claimed by a conditional UPDATE.</summary>
public sealed class ExpiryService(GigGateDb db)
{
    private const int BatchSize = 100;

    /// <returns>How many reservations this call released.</returns>
    public async Task<int> ReleaseExpiredAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var released = 0;
        while (true)
        {
            var due = await db.Reservations.AsNoTracking()
                .Where(r => r.Status == ReservationStatus.Active && r.ExpiresAt <= now)
                .OrderBy(r => r.ExpiresAt)
                .Take(BatchSize)
                .ToListAsync(ct);

            var releasedInBatch = 0;
            foreach (var reservation in due)
            {
                // One small transaction per reservation: the status flip and the counter release commit together.
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                if (await InventoryOps.ExpireIfDueAsync(db, reservation, now, ct))
                {
                    await tx.CommitAsync(ct);
                    releasedInBatch++;
                }
                else
                {
                    await tx.RollbackAsync(ct); // paid, or another worker got it first (UC-010 A1, A2)
                }
            }

            released += releasedInBatch;
            if (due.Count < BatchSize || releasedInBatch == 0) return released;
        }
    }
}

public sealed class ExpiryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ExpiryWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var released = await scope.ServiceProvider.GetRequiredService<ExpiryService>()
                    .ReleaseExpiredAsync(clock.GetUtcNow(), stoppingToken);
                if (released > 0) log.LogInformation("Released {Count} expired reservations", released); // counts only, no PII
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogError(ex, "Expiry sweep failed; will retry on the next tick");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
