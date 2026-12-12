using System.Collections.Concurrent;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Time;

namespace FocusGuard.Service.Ipc;

/// <summary>
/// Holds the random-text challenge for each lock in memory only. A challenge can be used for
/// exactly one unlock attempt and expires after 10 minutes, so typos mean typing a fresh string.
/// </summary>
public sealed class UnlockChallengeStore(ISystemClock clock)
{
    private static readonly long LifetimeMs = (long)TimeSpan.FromMinutes(10).TotalMilliseconds;
    private readonly ConcurrentDictionary<long, (string Text, long IssuedUptimeMs, string BootId)> _challenges = new();

    public string Issue(long lockId, int length)
    {
        var text = RandomTextChallenge.Generate(length);
        _challenges[lockId] = (text, clock.UptimeMs, clock.BootId);
        return text;
    }

    public string? Take(long lockId)
    {
        if (!_challenges.TryRemove(lockId, out var c))
            return null;

        var age = clock.UptimeMs - c.IssuedUptimeMs;
        return c.BootId == clock.BootId && age >= 0 && age < LifetimeMs ? c.Text : null;
    }
}
