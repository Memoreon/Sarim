using Sarim.Core.Locking;
using Sarim.Core.Models;

namespace Sarim.Core.Ipc;

/// <summary>Command names sent from Sarim.UI to Sarim.Service over the named pipe.</summary>
public static class IpcCommands
{
    public const string GetStatus = "status.get";

    public const string GetBlockLists = "blocklists.list";
    public const string CreateBlockList = "blocklists.create";      // CreateBlockListRequest -> BlockList
    public const string RenameBlockList = "blocklists.rename";      // RenameBlockListRequest
    public const string SetBlockListEnabled = "blocklists.enable";  // SetEnabledRequest
    public const string DeleteBlockList = "blocklists.delete";      // IdRequest
    public const string AddRule = "rules.add";                      // AddRuleRequest -> BlockRule
    public const string RemoveRule = "rules.remove";                // IdRequest

    public const string GetSchedules = "schedules.list";
    public const string SaveSchedule = "schedules.save";            // Schedule (Id 0 = create) -> Schedule
    public const string DeleteSchedule = "schedules.delete";        // IdRequest

    public const string CreateLock = "locks.create";                // CreateLockRequest -> LockSummary
    public const string RequestUnlockChallenge = "locks.challenge"; // IdRequest -> UnlockChallenge
    public const string SubmitUnlockChallenge = "locks.unlock";     // SubmitUnlockRequest
    public const string RemoveLock = "locks.remove";                // IdRequest (only when not enforcing)

    public const string GetLogs = "logs.list";                      // GetLogsRequest -> LogEntry[]

    public const string GetSettings = "settings.get";               // -> ServiceSettings
    public const string SaveSettings = "settings.save";             // ServiceSettings (loosening refused while locked)
}

public static class IpcErrorCodes
{
    public const string LockActive = "lock_active";
    public const string NotFound = "not_found";
    public const string InvalidRequest = "invalid_request";
    public const string UnknownCommand = "unknown_command";
    public const string Unauthorized = "unauthorized";
    public const string InternalError = "internal_error";
}

public sealed record IdRequest(long Id);
public sealed record CreateBlockListRequest(string Name);
public sealed record RenameBlockListRequest(long Id, string Name);
public sealed record SetEnabledRequest(long Id, bool Enabled);
public sealed record AddRuleRequest(long BlockListId, RuleType Type, string Value);
public sealed record GetLogsRequest(int Limit = 100);

public sealed record CreateLockRequest(
    LockType Type,
    long? BlockListId = null,
    long? ScheduleId = null,
    double? DurationSeconds = null,
    int? RandomTextLength = null);

public sealed record UnlockChallenge(long LockId, string Text);
public sealed record SubmitUnlockRequest(long LockId, string Text);

public sealed record LockSummary(
    long Id,
    LockType Type,
    LockStatus Status,
    long? BlockListId,
    long? ScheduleId,
    bool IsEnforcing,
    double? RemainingSeconds,
    bool CanUnlockWithText)
{
    public static LockSummary From(LockEvaluation evaluation)
    {
        var l = evaluation.Lock;
        return new LockSummary(
            l.Id, l.Type, l.Status, l.BlockListId, l.ScheduleId,
            evaluation.IsEnforcing,
            evaluation.Remaining?.TotalSeconds,
            CanUnlockWithText: l.Type == LockType.RandomText && l.Status == LockStatus.Active);
    }
}

/// <param name="DataDirectory">
/// The folder the service keeps its database and token in (a dev service runs on dev-data/). Null from services
/// older than this field; see <see cref="ServiceStatusExtensions.DisplayDataDirectory"/>.
/// </param>
public sealed record ServiceStatus(
    string ServiceVersion,
    bool StrictEnforcementAllowed,
    bool WebBlockActive,
    bool AnyLockEnforcing,
    IReadOnlyList<LockSummary> Locks,
    int BlockedAttemptsToday,
    DateTimeOffset ServerTimeUtc,
    IReadOnlyList<BrowserHeartbeat> Browsers,
    string? DataDirectory = null);

/// <param name="Connected">A heartbeat arrived within the timeout, so the browser watchdog leaves it alone.</param>
public sealed record BrowserHeartbeat(string Browser, bool Connected, DateTimeOffset? LastSeenUtc);
