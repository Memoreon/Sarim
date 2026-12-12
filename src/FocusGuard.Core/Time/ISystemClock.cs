namespace FocusGuard.Core.Time;

public interface ISystemClock
{
    /// <summary>Wall-clock time. The user can change this.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>Monotonic milliseconds since boot (<see cref="Environment.TickCount64"/>). Unaffected by clock changes.</summary>
    long UptimeMs { get; }

    /// <summary>Identifies the current boot session; changes on every restart.</summary>
    string BootId { get; }
}
