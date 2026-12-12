namespace FocusGuard.Core.Time;

/// <summary>
/// Tamper-resistant countdown. Progress is accumulated in <see cref="ElapsedMs"/> and only
/// advanced by trusted time:
/// <list type="bullet">
/// <item>Within one boot session, by the monotonic uptime delta — wall-clock changes are ignored.</item>
/// <item>Across a reboot (uptime restarts), by the wall-clock gap, clamped to zero so setting the
/// clock backwards never adds time. Moving the clock forward while powered off is a known limit.</item>
/// </list>
/// The service should call <see cref="Advance"/> and persist the result regularly so little
/// progress is lost on an unexpected shutdown.
/// </summary>
public sealed record LockTimeline(
    long DurationMs,
    long ElapsedMs,
    long CheckpointUptimeMs,
    DateTimeOffset CheckpointUtc,
    string CheckpointBootId)
{
    public TimeSpan Duration => TimeSpan.FromMilliseconds(DurationMs);
    public TimeSpan Elapsed => TimeSpan.FromMilliseconds(ElapsedMs);
    public TimeSpan Remaining => TimeSpan.FromMilliseconds(Math.Max(0, DurationMs - ElapsedMs));
    public bool IsComplete => ElapsedMs >= DurationMs;

    public static LockTimeline Start(TimeSpan duration, ISystemClock clock)
    {
        if (duration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(duration), duration, "Lock duration must be positive.");

        return new LockTimeline((long)duration.TotalMilliseconds, 0, clock.UptimeMs, clock.UtcNow, clock.BootId);
    }

    public LockTimeline Advance(ISystemClock clock)
    {
        var uptime = clock.UptimeMs;
        var now = clock.UtcNow;
        var sameBoot = clock.BootId == CheckpointBootId && uptime >= CheckpointUptimeMs;

        var delta = sameBoot
            ? uptime - CheckpointUptimeMs
            : Math.Max(0, (long)(now - CheckpointUtc).TotalMilliseconds);

        return this with
        {
            ElapsedMs = Math.Min(DurationMs, ElapsedMs + delta),
            CheckpointUptimeMs = uptime,
            CheckpointUtc = now,
            CheckpointBootId = clock.BootId,
        };
    }
}
