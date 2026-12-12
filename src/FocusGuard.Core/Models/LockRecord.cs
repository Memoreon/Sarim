using FocusGuard.Core.Time;

namespace FocusGuard.Core.Models;

public enum LockType
{
    Timer,
    Schedule,
    RandomText,
    Restart,
    FrozenTurkey,
}

public enum LockStatus
{
    Active,
    Expired,
    UnlockedEarly,
}

/// <summary>
/// A persisted strict lock. A null <see cref="BlockListId"/> means the lock applies globally.
/// </summary>
public sealed record LockRecord
{
    public long Id { get; init; }
    public LockType Type { get; init; }
    public long? BlockListId { get; init; }
    public long? ScheduleId { get; init; }
    public DateTimeOffset CreatedUtc { get; init; }
    public LockStatus Status { get; init; } = LockStatus.Active;
    public DateTimeOffset? EndedUtc { get; init; }

    /// <summary>Tamper-resistant countdown for Timer, Frozen Turkey and timed Random-Text locks.</summary>
    public LockTimeline? Timeline { get; init; }

    /// <summary>Boot session the lock was created in (Restart locks).</summary>
    public string? BootId { get; init; }

    /// <summary>Length of the text that must be typed to unlock early (Random-Text locks).</summary>
    public int? RandomTextLength { get; init; }
}
