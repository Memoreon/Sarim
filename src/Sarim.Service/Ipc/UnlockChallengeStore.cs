using System.Collections.Concurrent;
using Sarim.Core.Locking;
using Sarim.Core.Time;

namespace Sarim.Service.Ipc;

public enum ChallengeTakeOutcome
{
    /// <summary>The challenge is valid and its text should be compared with what the user typed.</summary>
    Ready,
    /// <summary>No challenge, or it expired or belongs to a previous boot.</summary>
    Missing,
    /// <summary>Submitted faster than a person could type the challenge; the challenge is burned and counts as a failure.</summary>
    TooFast,
}

public readonly record struct ChallengeTake(ChallengeTakeOutcome Outcome, string? Text);

/// <summary>
/// Holds the random-text challenge for each lock in memory only. A challenge can be used for
/// exactly one unlock attempt and expires after 10 minutes, so typos mean typing a fresh string.
/// <para>
/// Script resistance: a challenge cannot be answered sooner than <see cref="MinMsPerCharacter"/> per character after it
/// was issued (monotonic uptime, so the wall clock cannot be used to skip it), and every failed or too-fast attempt
/// doubles a per-lock cool-down (<see cref="BaseBackoff"/> up to <see cref="MaxBackoff"/>) during which no new challenge
/// is issued.
/// </para>
/// </summary>
public sealed class UnlockChallengeStore(ISystemClock clock)
{
    public const long MinMsPerCharacter = 120;
    public static readonly TimeSpan BaseBackoff = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    private static readonly long LifetimeMs = (long)TimeSpan.FromMinutes(10).TotalMilliseconds;
    private readonly ConcurrentDictionary<long, (string Text, long IssuedUptimeMs, string BootId)> _challenges = new();
    private readonly ConcurrentDictionary<long, (int Count, long UntilUptimeMs, string BootId)> _failures = new();

    /// <summary>Minimum time between issuing a challenge of <paramref name="length"/> characters and accepting an answer.</summary>
    public static TimeSpan MinimumTypingTime(int length) => TimeSpan.FromMilliseconds(Math.Max(0, length) * MinMsPerCharacter);

    /// <summary>Backoff after <paramref name="failures"/> consecutive failures: 2 s, 4 s, 8 s … capped at 5 minutes.</summary>
    public static TimeSpan BackoffFor(int failures)
    {
        if (failures <= 0) return TimeSpan.Zero;
        var ms = BaseBackoff.TotalMilliseconds * Math.Pow(2, Math.Min(failures - 1, 30));
        return TimeSpan.FromMilliseconds(Math.Min(ms, MaxBackoff.TotalMilliseconds));
    }

    /// <summary>Issues a fresh challenge, unless the lock is cooling down after failed attempts.</summary>
    public bool TryIssue(long lockId, int length, out string text, out TimeSpan retryAfter)
    {
        retryAfter = RemainingBackoff(lockId);
        if (retryAfter > TimeSpan.Zero)
        {
            text = string.Empty;
            return false;
        }

        text = RandomTextChallenge.Generate(length);
        _challenges[lockId] = (text, clock.UptimeMs, clock.BootId);
        return true;
    }

    /// <summary>Removes the challenge (one attempt per challenge) and says whether it may be compared.</summary>
    public ChallengeTake Take(long lockId)
    {
        if (!_challenges.TryRemove(lockId, out var c))
            return new ChallengeTake(ChallengeTakeOutcome.Missing, null);

        var age = clock.UptimeMs - c.IssuedUptimeMs;
        if (c.BootId != clock.BootId || age < 0 || age >= LifetimeMs)
            return new ChallengeTake(ChallengeTakeOutcome.Missing, null);

        if (age < (long)MinimumTypingTime(c.Text.Length).TotalMilliseconds)
        {
            RecordFailure(lockId);
            return new ChallengeTake(ChallengeTakeOutcome.TooFast, null);
        }

        return new ChallengeTake(ChallengeTakeOutcome.Ready, c.Text);
    }

    /// <summary>Counts a failed attempt and starts (or doubles) the cool-down for this lock.</summary>
    public TimeSpan RecordFailure(long lockId)
    {
        var updated = _failures.AddOrUpdate(lockId,
            _ => (1, clock.UptimeMs + (long)BackoffFor(1).TotalMilliseconds, clock.BootId),
            (_, f) =>
            {
                var count = f.BootId == clock.BootId ? f.Count + 1 : 1;
                return (count, clock.UptimeMs + (long)BackoffFor(count).TotalMilliseconds, clock.BootId);
            });
        return TimeSpan.FromMilliseconds(updated.UntilUptimeMs - clock.UptimeMs);
    }

    /// <summary>Clears the failure history after a successful unlock.</summary>
    public void Reset(long lockId)
    {
        _failures.TryRemove(lockId, out _);
        _challenges.TryRemove(lockId, out _);
    }

    public TimeSpan RemainingBackoff(long lockId)
    {
        if (!_failures.TryGetValue(lockId, out var f) || f.BootId != clock.BootId)
            return TimeSpan.Zero;
        var remaining = f.UntilUptimeMs - clock.UptimeMs;
        return remaining > 0 ? TimeSpan.FromMilliseconds(remaining) : TimeSpan.Zero;
    }
}
