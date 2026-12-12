using System.Collections.Concurrent;
using FocusGuard.Core.Time;

namespace FocusGuard.Core.Enforcement;

/// <summary>
/// Tracks the last extension heartbeat per browser. Freshness is judged on monotonic uptime within
/// the same boot session, so changing the system clock cannot keep a stale heartbeat alive.
/// </summary>
public sealed class HeartbeatTracker(ISystemClock clock, TimeSpan? timeout = null)
{
    private readonly long _timeoutMs =
        (long)(timeout ?? TimeSpan.FromMilliseconds(FocusGuardConstants.ExtensionHeartbeatTimeoutMs)).TotalMilliseconds;

    private readonly ConcurrentDictionary<string, Beat> _beats = new(StringComparer.OrdinalIgnoreCase);

    public void Record(string browser) =>
        _beats[browser.Trim()] = new Beat(clock.UptimeMs, clock.BootId, clock.UtcNow);

    public bool IsAlive(string browser)
    {
        if (!_beats.TryGetValue(browser.Trim(), out var beat) || beat.BootId != clock.BootId)
            return false;

        var age = clock.UptimeMs - beat.UptimeMs;
        return age >= 0 && age < _timeoutMs;
    }

    public DateTimeOffset? LastSeenUtc(string browser) =>
        _beats.TryGetValue(browser.Trim(), out var beat) ? beat.WallClockUtc : null;

    private sealed record Beat(long UptimeMs, string BootId, DateTimeOffset WallClockUtc);
}
