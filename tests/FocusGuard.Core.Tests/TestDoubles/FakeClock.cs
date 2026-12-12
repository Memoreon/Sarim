using FocusGuard.Core.Time;

namespace FocusGuard.Core.Tests.TestDoubles;

/// <summary>
/// Controllable clock. Wall-clock time and monotonic uptime can be moved independently
/// so tests can simulate a user tampering with the Windows system clock.
/// </summary>
public sealed class FakeClock : ISystemClock
{
    private int _bootCounter = 1;

    public FakeClock(DateTimeOffset? utcNow = null, long uptimeMs = 3_600_000)
    {
        UtcNow = utcNow ?? new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero); // a Monday
        UptimeMs = uptimeMs;
        BootId = "boot-1";
    }

    public DateTimeOffset UtcNow { get; private set; }
    public long UptimeMs { get; private set; }
    public string BootId { get; private set; }

    /// <summary>Real time passes: wall clock and uptime both move forward.</summary>
    public void Advance(TimeSpan by)
    {
        UtcNow += by;
        UptimeMs += (long)by.TotalMilliseconds;
    }

    /// <summary>User changes the Windows clock; uptime is unaffected.</summary>
    public void SetWallClock(DateTimeOffset utcNow) => UtcNow = utcNow;

    /// <summary>Only uptime advances (e.g. the wall clock was set back at the same moment).</summary>
    public void AdvanceUptimeOnly(TimeSpan by) => UptimeMs += (long)by.TotalMilliseconds;

    /// <summary>Simulates a reboot: new boot id, uptime restarts, wall clock moves by <paramref name="wallClockDelta"/>.</summary>
    public void Reboot(TimeSpan wallClockDelta, long uptimeAfterBootMs = 30_000)
    {
        _bootCounter++;
        BootId = $"boot-{_bootCounter}";
        UtcNow += wallClockDelta;
        UptimeMs = uptimeAfterBootMs;
    }
}
