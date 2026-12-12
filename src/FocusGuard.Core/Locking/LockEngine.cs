using FocusGuard.Core.Models;
using FocusGuard.Core.Scheduling;
using FocusGuard.Core.Time;

namespace FocusGuard.Core.Locking;

/// <param name="Lock">The lock with its timeline/status brought up to date — persist this.</param>
/// <param name="IsEnforcing">True while the lock prevents editing, pausing or stopping its blocklist.</param>
/// <param name="Remaining">Time left, or null when the lock has no fixed end (Restart, open-ended Random-Text).</param>
public sealed record LockEvaluation(LockRecord Lock, bool IsEnforcing, TimeSpan? Remaining);

/// <summary>Pure lock state machine: Active → Expired | UnlockedEarly (both terminal).</summary>
public static class LockEngine
{
    public static LockRecord CreateTimer(TimeSpan duration, long? blockListId, ISystemClock clock) =>
        NewLock(LockType.Timer, clock) with { BlockListId = blockListId, Timeline = LockTimeline.Start(duration, clock) };

    public static LockRecord CreateFrozenTurkey(TimeSpan duration, ISystemClock clock) =>
        NewLock(LockType.FrozenTurkey, clock) with { Timeline = LockTimeline.Start(duration, clock) };

    public static LockRecord CreateRestart(long? blockListId, ISystemClock clock) =>
        NewLock(LockType.Restart, clock) with { BlockListId = blockListId, BootId = clock.BootId };

    public static LockRecord CreateRandomText(long? blockListId, int textLength, TimeSpan? duration, ISystemClock clock)
    {
        if (textLength is < RandomTextChallenge.MinLength or > RandomTextChallenge.MaxLength)
            throw new ArgumentOutOfRangeException(nameof(textLength), textLength,
                $"Length must be between {RandomTextChallenge.MinLength} and {RandomTextChallenge.MaxLength}.");

        return NewLock(LockType.RandomText, clock) with
        {
            BlockListId = blockListId,
            RandomTextLength = textLength,
            Timeline = duration is { } d ? LockTimeline.Start(d, clock) : null,
        };
    }

    public static LockRecord CreateSchedule(long scheduleId, long blockListId, ISystemClock clock) =>
        NewLock(LockType.Schedule, clock) with { ScheduleId = scheduleId, BlockListId = blockListId };

    public static LockEvaluation Evaluate(
        LockRecord lck, ISystemClock clock, Func<long, Schedule?> scheduleLookup, TimeZoneInfo timeZone)
    {
        if (lck.Status != LockStatus.Active)
            return new LockEvaluation(lck, false, null);

        switch (lck.Type)
        {
            case LockType.Timer:
            case LockType.FrozenTurkey:
            case LockType.RandomText when lck.Timeline is not null:
            {
                var timeline = lck.Timeline!.Advance(clock);
                var updated = lck with { Timeline = timeline };
                return timeline.IsComplete
                    ? Expire(updated, clock)
                    : new LockEvaluation(updated, true, timeline.Remaining);
            }

            case LockType.RandomText:
                return new LockEvaluation(lck, true, null);

            case LockType.Restart:
                return lck.BootId == clock.BootId
                    ? new LockEvaluation(lck, true, null)
                    : Expire(lck, clock);

            case LockType.Schedule:
            {
                var schedule = lck.ScheduleId is { } id ? scheduleLookup(id) : null;
                if (schedule is null)
                    return Expire(lck, clock);

                var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone).DateTime;
                if (!schedule.Enabled)
                    return new LockEvaluation(lck, false, null);

                var end = ScheduleEngine.GetActiveBlockEnd(schedule.Windows, localNow);
                return end switch
                {
                    null => new LockEvaluation(lck, false, null),
                    { } e when e == DateTime.MaxValue => new LockEvaluation(lck, true, null),
                    { } e => new LockEvaluation(lck, true, e - localNow),
                };
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(lck), lck.Type, "Unknown lock type.");
        }
    }

    public static bool TryUnlockWithText(LockRecord lck, string challenge, string? typed, ISystemClock clock, out LockRecord updated)
    {
        updated = lck;

        if (lck.Type != LockType.RandomText || lck.Status != LockStatus.Active)
            return false;
        if (lck.RandomTextLength is not { } required || challenge.Length < required)
            return false;
        if (!RandomTextChallenge.Matches(challenge, typed))
            return false;

        updated = lck with { Status = LockStatus.UnlockedEarly, EndedUtc = clock.UtcNow };
        return true;
    }

    /// <summary>A blocklist is read-only while any enforcing lock targets it or is global (null blocklist).</summary>
    public static bool IsBlockListEditable(long blockListId, IEnumerable<LockEvaluation> evaluations) =>
        !evaluations.Any(e => e.IsEnforcing && (e.Lock.BlockListId is null || e.Lock.BlockListId == blockListId));

    private static LockRecord NewLock(LockType type, ISystemClock clock) =>
        new() { Type = type, CreatedUtc = clock.UtcNow, Status = LockStatus.Active };

    private static LockEvaluation Expire(LockRecord lck, ISystemClock clock) =>
        new(lck with { Status = LockStatus.Expired, EndedUtc = clock.UtcNow }, false, TimeSpan.Zero);
}
