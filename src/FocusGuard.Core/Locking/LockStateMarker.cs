using System.Text.Json;
using FocusGuard.Core.IO;
using FocusGuard.Core.Ipc;

namespace FocusGuard.Core.Locking;

/// <param name="EnforcedUntilUtc">When the last timed lock ends; null when no lock enforces or one is open-ended.</param>
/// <param name="UntilRestart">At least one enforcing lock has no end time (restart, schedule or random-text lock).</param>
public sealed record LockStateFile(
    bool AnyLockEnforcing,
    int EnforcingLockCount,
    DateTimeOffset? EnforcedUntilUtc,
    bool UntilRestart,
    DateTimeOffset UpdatedUtc);

/// <summary>
/// Writes <c>%ProgramData%\FocusGuard\lock-state.json</c> so tools that cannot open the SQLite database
/// (scripts/uninstall-service.ps1) can tell whether a strict lock is in force, even while the service is stopped.
/// The database stays the source of truth; this file is a read-only hint, rewritten only when the state changes.
/// </summary>
public sealed class LockStateMarker(string path)
{
    private readonly record struct StateKey(int Count, bool Open, long EndMinute);

    private StateKey? _last;

    public string Path => path;

    /// <returns>True when the file was (re)written.</returns>
    public bool Update(IReadOnlyCollection<LockSummary> locks, DateTimeOffset nowUtc)
    {
        var enforcing = locks.Where(l => l.IsEnforcing).ToList();
        var open = enforcing.Any(l => l.RemainingSeconds is null);
        DateTimeOffset? until = enforcing.Count == 0 || open
            ? null
            : nowUtc.AddSeconds(enforcing.Max(l => l.RemainingSeconds!.Value));

        // Remaining time ticks down every second; only a jump of more than a minute (new or extended lock) is a change.
        var key = new StateKey(enforcing.Count, open, until is { } u ? u.ToUnixTimeSeconds() / 60 : 0);
        if (_last is { } last && last.Count == key.Count && last.Open == key.Open && Math.Abs(last.EndMinute - key.EndMinute) <= 1)
            return false;

        SafeFile.WriteAllTextAtomic(path, JsonSerializer.Serialize(
            new LockStateFile(enforcing.Count > 0, enforcing.Count, until, open, nowUtc), IpcJson.Options));
        _last = key;
        return true;
    }

    public static LockStateFile? Read(string path)
    {
        try
        {
            var json = SafeFile.TryReadAllText(path);
            return json is null ? null : JsonSerializer.Deserialize<LockStateFile>(json, IpcJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
