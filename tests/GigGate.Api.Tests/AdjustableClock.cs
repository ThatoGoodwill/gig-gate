namespace GigGate.Api.Tests;

/// <summary>
/// A clock tests can move forward, so "ten minutes later" does not need a ten-minute wait.
/// It starts at real time. Only the API's own clock moves: JWT validation still uses real time,
/// so sign everyone in BEFORE advancing, or a freshly issued token would look "not yet valid".
/// </summary>
public sealed class AdjustableClock : TimeProvider
{
    private long _offsetTicks;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _offsetTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);
}
