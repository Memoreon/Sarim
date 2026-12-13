using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Ipc;
using Sarim.Core.Locking;
using Sarim.Core.Models;
using Sarim.Core.Time;
using Sarim.Service.Enforcement;
using Microsoft.Data.Sqlite;

namespace Sarim.Service.Ipc;

/// <summary>The resolved data folder this service instance runs on (reported in <c>status.get</c>).</summary>
public sealed record ServiceDataLocation(string DataDirectory);

public interface IIpcRequestHandler
{
    /// <param name="caller">The connecting client, as identified by the transport (pipe client process id).</param>
    Task<IpcResponse> HandleAsync(IpcRequest request, IpcCaller caller, CancellationToken cancellationToken);
}

/// <summary>
/// Executes UI commands. Anything that would loosen a block (remove/disable/delete/edit) is refused with
/// <see cref="IpcErrorCodes.LockActive"/> while an enforcing lock covers the target; tightening
/// (create list, add rule, enable, new lock) is always allowed. New locks may only be requested from the active
/// interactive console session (<see cref="IInteractiveSessionValidator"/>), and random-text unlocks are rate limited
/// by <see cref="UnlockChallengeStore"/>.
/// </summary>
public sealed class CommandDispatcher(BlockListRepository blockLists, ScheduleRepository schedules, LockRepository locks,
    LogRepository logs, SettingsRepository settings, EnforcementEngine engine, ISystemClock clock, ISystemEnvironmentGuard guard,
    UnlockChallengeStore challenges, IInteractiveSessionValidator sessions, HeartbeatTracker heartbeats, TimeZoneInfo timeZone, ILogger<CommandDispatcher> logger,
    ServiceDataLocation? dataLocation = null) : IIpcRequestHandler
{
    private static readonly TimeSpan MaxLockDuration = TimeSpan.FromDays(366);
    private static readonly string ServiceVersion =
        typeof(CommandDispatcher).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    public async Task<IpcResponse> HandleAsync(IpcRequest request, IpcCaller caller, CancellationToken cancellationToken)
    {
        var id = request.RequestId;
        try
        {
            return request.Command switch
            {
                IpcCommands.GetStatus => IpcResponse.Ok(id, await GetStatusAsync(cancellationToken)),
                IpcCommands.GetBlockLists => IpcResponse.Ok(id, await blockLists.GetAllAsync(cancellationToken)),
                IpcCommands.CreateBlockList => await CreateBlockListAsync(id, Payload<CreateBlockListRequest>(request), cancellationToken),
                IpcCommands.RenameBlockList => await RenameBlockListAsync(id, Payload<RenameBlockListRequest>(request), cancellationToken),
                IpcCommands.SetBlockListEnabled => await SetEnabledAsync(id, Payload<SetEnabledRequest>(request), cancellationToken),
                IpcCommands.DeleteBlockList => await DeleteBlockListAsync(id, Payload<IdRequest>(request), cancellationToken),
                IpcCommands.AddRule => await AddRuleAsync(id, Payload<AddRuleRequest>(request), cancellationToken),
                IpcCommands.RemoveRule => await RemoveRuleAsync(id, Payload<IdRequest>(request), cancellationToken),
                IpcCommands.GetSchedules => IpcResponse.Ok(id, await schedules.GetAllAsync(cancellationToken)),
                IpcCommands.SaveSchedule => await SaveScheduleAsync(id, Payload<Schedule>(request), cancellationToken),
                IpcCommands.DeleteSchedule => await DeleteScheduleAsync(id, Payload<IdRequest>(request), cancellationToken),
                IpcCommands.CreateLock => await CreateLockAsync(id, caller, Payload<CreateLockRequest>(request), cancellationToken),
                IpcCommands.RequestUnlockChallenge => await IssueChallengeAsync(id, Payload<IdRequest>(request), cancellationToken),
                IpcCommands.SubmitUnlockChallenge => await SubmitChallengeAsync(id, Payload<SubmitUnlockRequest>(request), cancellationToken),
                IpcCommands.RemoveLock => await RemoveLockAsync(id, Payload<IdRequest>(request), cancellationToken),
                IpcCommands.GetLogs => IpcResponse.Ok(id, await logs.GetRecentAsync(request.GetPayload<GetLogsRequest>()?.Limit ?? 100, cancellationToken)),
                IpcCommands.GetSettings => IpcResponse.Ok(id, await settings.GetAsync(cancellationToken)),
                IpcCommands.SaveSettings => await SaveSettingsAsync(id, Payload<ServiceSettings>(request), cancellationToken),
                _ => IpcResponse.Fail(id, IpcErrorCodes.UnknownCommand, $"Unknown command '{request.Command}'."),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ArgumentException ex)
        {
            return IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest, ex.Message);
        }
        catch (JsonException)
        {
            return IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest, "The request payload is malformed.");
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19) // SQLITE_CONSTRAINT
        {
            return IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest, "An item with that name already exists.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "IPC command {Command} failed.", request.Command);
            return IpcResponse.Fail(id, IpcErrorCodes.InternalError, "Internal service error.");
        }
    }

    private async Task<ServiceStatus> GetStatusAsync(CancellationToken ct)
    {
        var snapshot = await engine.RefreshAsync(ct);
        var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone);
        var localMidnight = new DateTimeOffset(localNow.Date, localNow.Offset);

        return new ServiceStatus(
            ServiceVersion,
            guard.IsStrictEnforcementAllowed(),
            snapshot.Rules.WebBlockActive,
            snapshot.AnyLockEnforcing,
            snapshot.Locks.Select(LockSummary.From).ToList(),
            await logs.CountSinceAsync(LogKind.Block, localMidnight, ct),
            clock.UtcNow,
            heartbeats.KnownBrowsers.Select(b => new BrowserHeartbeat(b, heartbeats.IsAlive(b), heartbeats.LastSeenUtc(b))).ToList(),
            dataLocation?.DataDirectory);
    }

    private async Task<IpcResponse> CreateBlockListAsync(Guid id, CreateBlockListRequest req, CancellationToken ct)
    {
        var list = await blockLists.CreateAsync(req.Name, ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id, list);
    }

    private async Task<IpcResponse> RenameBlockListAsync(Guid id, RenameBlockListRequest req, CancellationToken ct)
    {
        if (await RequireEditableAsync(id, req.Id, ct) is { } refusal) return refusal;
        return await blockLists.RenameAsync(req.Id, req.Name, ct) ? IpcResponse.Ok(id) : NotFound(id, "Blocklist");
    }

    private async Task<IpcResponse> SetEnabledAsync(Guid id, SetEnabledRequest req, CancellationToken ct)
    {
        if (!req.Enabled && await RequireEditableAsync(id, req.Id, ct) is { } refusal) return refusal;
        if (!await blockLists.SetEnabledAsync(req.Id, req.Enabled, ct)) return NotFound(id, "Blocklist");
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id);
    }

    private async Task<IpcResponse> DeleteBlockListAsync(Guid id, IdRequest req, CancellationToken ct)
    {
        if (await blockLists.GetAsync(req.Id, ct) is null) return NotFound(id, "Blocklist");
        if (await RequireEditableAsync(id, req.Id, ct) is { } refusal) return refusal;
        await blockLists.DeleteAsync(req.Id, ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id);
    }

    private async Task<IpcResponse> AddRuleAsync(Guid id, AddRuleRequest req, CancellationToken ct)
    {
        if (await blockLists.GetAsync(req.BlockListId, ct) is null) return NotFound(id, "Blocklist");
        var rule = await blockLists.AddRuleAsync(req.BlockListId, req.Type, req.Value, ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id, rule);
    }

    private async Task<IpcResponse> RemoveRuleAsync(Guid id, IdRequest req, CancellationToken ct)
    {
        var rule = await blockLists.GetRuleAsync(req.Id, ct);
        if (rule is null) return NotFound(id, "Rule");
        if (await RequireEditableAsync(id, rule.BlockListId, ct) is { } refusal) return refusal;
        await blockLists.RemoveRuleAsync(req.Id, ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id);
    }

    private async Task<IpcResponse> SaveScheduleAsync(Guid id, Schedule schedule, CancellationToken ct)
    {
        if (await blockLists.GetAsync(schedule.BlockListId, ct) is null) return NotFound(id, "Blocklist");

        Schedule saved;
        if (schedule.Id == 0)
        {
            saved = await schedules.CreateAsync(schedule, ct);
        }
        else
        {
            var existing = await schedules.GetAsync(schedule.Id, ct);
            if (existing is null) return NotFound(id, "Schedule");
            if (await RequireEditableAsync(id, existing.BlockListId, ct) is { } refusal) return refusal;
            await schedules.UpdateAsync(schedule, ct);
            saved = schedule;
        }

        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id, saved);
    }

    private async Task<IpcResponse> DeleteScheduleAsync(Guid id, IdRequest req, CancellationToken ct)
    {
        var existing = await schedules.GetAsync(req.Id, ct);
        if (existing is null) return NotFound(id, "Schedule");
        if (await RequireEditableAsync(id, existing.BlockListId, ct) is { } refusal) return refusal;
        await schedules.DeleteAsync(req.Id, ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id);
    }

    private async Task<IpcResponse> CreateLockAsync(Guid id, IpcCaller caller, CreateLockRequest req, CancellationToken ct)
    {
        if (!sessions.IsInteractiveConsoleCaller(caller))
        {
            logger.LogWarning("Refused lock creation from process {Pid} outside the active console session.", caller.ProcessId);
            return IpcResponse.Fail(id, IpcErrorCodes.Unauthorized, "Locks can only be created from the signed-in desktop session.");
        }

        if (req.BlockListId is { } listId && await blockLists.GetAsync(listId, ct) is null)
            return NotFound(id, "Blocklist");

        LockRecord lck;
        switch (req.Type)
        {
            case LockType.Timer:
                lck = LockEngine.CreateTimer(RequireDuration(req), req.BlockListId, clock);
                break;
            case LockType.WorkstationLock:
                lck = LockEngine.CreateWorkstationLock(RequireDuration(req), clock);
                break;
            case LockType.Restart:
                lck = LockEngine.CreateRestart(req.BlockListId, clock);
                break;
            case LockType.RandomText:
                lck = LockEngine.CreateRandomText(req.BlockListId, req.RandomTextLength ?? 50,
                    req.DurationSeconds is null ? null : RequireDuration(req), clock);
                break;
            case LockType.Schedule:
                var scheduleId = req.ScheduleId ?? throw new ArgumentException("A schedule lock needs a ScheduleId.");
                var schedule = await schedules.GetAsync(scheduleId, ct);
                if (schedule is null) return NotFound(id, "Schedule");
                lck = LockEngine.CreateSchedule(schedule.Id, schedule.BlockListId, clock);
                break;
            default:
                throw new ArgumentException($"Unsupported lock type {req.Type}.");
        }

        var saved = await locks.AddAsync(lck, ct);
        await LogSystemAsync($"Lock {saved.Id} ({saved.Type}) created.", ct);

        var snapshot = await engine.RefreshAsync(ct);
        var evaluation = snapshot.Locks.FirstOrDefault(l => l.Lock.Id == saved.Id)
                         ?? new LockEvaluation(saved, false, null);
        return IpcResponse.Ok(id, LockSummary.From(evaluation));
    }

    private async Task<IpcResponse> IssueChallengeAsync(Guid id, IdRequest req, CancellationToken ct)
    {
        var lck = await locks.GetAsync(req.Id, ct);
        if (lck is null || lck.Status != LockStatus.Active) return NotFound(id, "Active lock");
        if (lck.Type != LockType.RandomText)
            return IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest, "Only random-text locks can be unlocked early.");

        if (!challenges.TryIssue(lck.Id, lck.RandomTextLength ?? 50, out var text, out var retryAfter))
            return TooManyAttempts(id, retryAfter);

        return IpcResponse.Ok(id, new UnlockChallenge(lck.Id, text));
    }

    private async Task<IpcResponse> SubmitChallengeAsync(Guid id, SubmitUnlockRequest req, CancellationToken ct)
    {
        var lck = await locks.GetAsync(req.LockId, ct);
        if (lck is null || lck.Status != LockStatus.Active) return NotFound(id, "Active lock");

        var take = challenges.Take(req.LockId);
        switch (take.Outcome)
        {
            case ChallengeTakeOutcome.Missing:
                return IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest, "No valid challenge. Request a new unlock challenge.");
            case ChallengeTakeOutcome.TooFast:
                await LogSystemAsync($"Rejected random-text unlock for lock {lck.Id}: submitted faster than it can be typed.", ct);
                return TooManyAttempts(id, challenges.RemainingBackoff(lck.Id));
        }

        if (!LockEngine.TryUnlockWithText(lck, take.Text!, req.Text, clock, out var unlocked))
        {
            var wait = challenges.RecordFailure(lck.Id);
            await LogSystemAsync($"Failed random-text unlock attempt for lock {lck.Id}.", ct);
            return IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest,
                string.Create(CultureInfo.InvariantCulture,
                    $"The text did not match. Wait {Math.Ceiling(wait.TotalSeconds)} seconds, then request a new challenge."));
        }

        challenges.Reset(lck.Id);
        await locks.UpdateAsync(unlocked, ct);
        await LogSystemAsync($"Lock {lck.Id} unlocked early with random text.", ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id);
    }

    private async Task<IpcResponse> RemoveLockAsync(Guid id, IdRequest req, CancellationToken ct)
    {
        var lck = await locks.GetAsync(req.Id, ct);
        if (lck is null || lck.Status != LockStatus.Active) return NotFound(id, "Active lock");

        var snapshot = await engine.RefreshAsync(ct);
        if (snapshot.Locks.Any(l => l.Lock.Id == req.Id && l.IsEnforcing))
            return IpcResponse.Fail(id, IpcErrorCodes.LockActive, "This lock is currently enforcing and cannot be removed.");

        await locks.UpdateAsync(lck with { Status = LockStatus.UnlockedEarly, EndedUtc = clock.UtcNow }, ct);
        await LogSystemAsync($"Lock {lck.Id} removed while not enforcing.", ct);
        await engine.RefreshAsync(ct);
        return IpcResponse.Ok(id);
    }

    private async Task<IpcResponse> SaveSettingsAsync(Guid id, ServiceSettings next, CancellationToken ct)
    {
        var current = await settings.GetAsync(ct);
        if (current.IsLoosenedBy(next) && (await engine.RefreshAsync(ct)).AnyLockEnforcing)
        {
            var message = current.DohEnforcementEnabled && !next.DohEnforcementEnabled
                ? "DNS-over-HTTPS enforcement can't be turned off while a lock is active."
                : "Task Manager lockdown can't be turned off while a lock is active.";
            return IpcResponse.Fail(id, IpcErrorCodes.LockActive, message);
        }

        await settings.SaveAsync(next, ct);
        if (current.DohEnforcementEnabled != next.DohEnforcementEnabled)
            await LogSettingAsync($"DNS-over-HTTPS enforcement {(next.DohEnforcementEnabled ? "enabled" : "disabled")}.", ct);
        if (current.TaskManagerLockEnabled != next.TaskManagerLockEnabled)
            await LogSettingAsync($"Task Manager lockdown {(next.TaskManagerLockEnabled ? "enabled" : "disabled")}.", ct);
        return IpcResponse.Ok(id);
    }

    private Task LogSettingAsync(string detail, CancellationToken ct) =>
        logs.AddAsync(new LogEntry { Kind = LogKind.System, Category = "settings", TimestampUtc = clock.UtcNow, Detail = detail }, ct);

    private async Task<IpcResponse?> RequireEditableAsync(Guid id, long blockListId, CancellationToken ct)
    {
        var snapshot = await engine.RefreshAsync(ct);
        return snapshot.IsBlockListEditable(blockListId)
            ? null
            : IpcResponse.Fail(id, IpcErrorCodes.LockActive, "This blocklist is protected by an active lock.");
    }

    private static TimeSpan RequireDuration(CreateLockRequest req)
    {
        if (req.DurationSeconds is not { } seconds || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0)
            throw new ArgumentException("A positive DurationSeconds is required.");

        // Bound-check the raw double first: TimeSpan.FromSeconds(1e20) throws OverflowException (an internal error).
        if (seconds > MaxLockDuration.TotalSeconds)
            throw new ArgumentException($"Locks cannot be longer than {MaxLockDuration.TotalDays} days.");
        return TimeSpan.FromSeconds(seconds);
    }

    private static IpcResponse TooManyAttempts(Guid id, TimeSpan retryAfter) =>
        IpcResponse.Fail(id, IpcErrorCodes.InvalidRequest, string.Create(CultureInfo.InvariantCulture,
            $"Too many unlock attempts. Wait {Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds))} seconds, then request a new challenge."));

    private static T Payload<T>(IpcRequest request) =>
        request.GetPayload<T>() ?? throw new ArgumentException("The request payload is missing.");

    private static IpcResponse NotFound(Guid id, string what) =>
        IpcResponse.Fail(id, IpcErrorCodes.NotFound, $"{what} not found.");

    private Task LogSystemAsync(string detail, CancellationToken ct) =>
        logs.AddAsync(new LogEntry { Kind = LogKind.System, Category = "lock", Detail = detail, TimestampUtc = clock.UtcNow }, ct);
}
