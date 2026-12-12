using System.IO;
using FocusGuard.Core;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;

namespace FocusGuard.UI.Services;

/// <summary>The service could not be reached over the named pipe (not running, starting, or not installed).</summary>
public sealed class ServiceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The service answered but refused the request (see <see cref="IpcErrorCodes"/>).</summary>
public sealed class ServiceRequestException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public bool IsLockRefusal => Code == IpcErrorCodes.LockActive;
}

/// <summary>Typed wrapper over <see cref="FocusGuardPipeClient"/>: one pipe connection per call.</summary>
public sealed class ServiceClient(FocusGuardPipeClient pipe)
{
    /// <summary>
    /// Release builds only talk to a pipe owned by LocalSystem/Administrators (the installed service), so a program
    /// squatting the pipe name while the service is down can't impersonate it. Debug builds also accept the
    /// developer's own <c>dotnet run</c> service.
    /// </summary>
    public static ServiceClient CreateDefault(TimeSpan connectTimeout) =>
#if DEBUG
        new(new FocusGuardPipeClient(FocusGuardConstants.PipeName, connectTimeout));
#else
        new(FocusGuardPipeClient.ForInstalledService(connectTimeout));
#endif

    public Task<ServiceStatus> GetStatusAsync(CancellationToken ct = default) => Call<ServiceStatus>(IpcCommands.GetStatus, null, ct);

    public Task<List<BlockList>> GetBlockListsAsync(CancellationToken ct = default) => Call<List<BlockList>>(IpcCommands.GetBlockLists, null, ct);
    public Task<BlockList> CreateBlockListAsync(string name) => Call<BlockList>(IpcCommands.CreateBlockList, new CreateBlockListRequest(name));
    public Task RenameBlockListAsync(long id, string name) => Call(IpcCommands.RenameBlockList, new RenameBlockListRequest(id, name));
    public Task SetBlockListEnabledAsync(long id, bool enabled) => Call(IpcCommands.SetBlockListEnabled, new SetEnabledRequest(id, enabled));
    public Task DeleteBlockListAsync(long id) => Call(IpcCommands.DeleteBlockList, new IdRequest(id));
    public Task<BlockRule> AddRuleAsync(long listId, RuleType type, string value) => Call<BlockRule>(IpcCommands.AddRule, new AddRuleRequest(listId, type, value));
    public Task RemoveRuleAsync(long ruleId) => Call(IpcCommands.RemoveRule, new IdRequest(ruleId));

    public Task<List<Schedule>> GetSchedulesAsync(CancellationToken ct = default) => Call<List<Schedule>>(IpcCommands.GetSchedules, null, ct);
    public Task<Schedule> SaveScheduleAsync(Schedule schedule) => Call<Schedule>(IpcCommands.SaveSchedule, schedule);
    public Task DeleteScheduleAsync(long id) => Call(IpcCommands.DeleteSchedule, new IdRequest(id));

    public Task<LockSummary> CreateLockAsync(CreateLockRequest request) => Call<LockSummary>(IpcCommands.CreateLock, request);
    public Task<UnlockChallenge> RequestUnlockChallengeAsync(long lockId) => Call<UnlockChallenge>(IpcCommands.RequestUnlockChallenge, new IdRequest(lockId));
    public Task SubmitUnlockAsync(long lockId, string text) => Call(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lockId, text));
    public Task RemoveLockAsync(long lockId) => Call(IpcCommands.RemoveLock, new IdRequest(lockId));

    public Task<List<LogEntry>> GetLogsAsync(int limit) => Call<List<LogEntry>>(IpcCommands.GetLogs, new GetLogsRequest(limit));

    public Task<ServiceSettings> GetSettingsAsync() => Call<ServiceSettings>(IpcCommands.GetSettings, null);
    public Task SaveSettingsAsync(ServiceSettings settings) => Call(IpcCommands.SaveSettings, settings);

    private async Task<T> Call<T>(string command, object? payload, CancellationToken ct = default)
    {
        var response = await Send(command, payload, ct);
        return response.GetPayload<T>() ?? throw new ServiceRequestException(IpcErrorCodes.InternalError, "The service sent an empty reply.");
    }

    private Task Call(string command, object? payload, CancellationToken ct = default) => Send(command, payload, ct);

    private async Task<IpcResponse> Send(string command, object? payload, CancellationToken ct)
    {
        var request = payload is null ? new IpcRequest(command) : IpcRequest.Create(command, payload);
        IpcResponse response;
        try
        {
            response = await pipe.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            throw new ServiceUnavailableException("The FocusGuard service isn't reachable.", ex);
        }

        if (!response.Success)
            throw new ServiceRequestException(response.ErrorCode ?? IpcErrorCodes.InternalError, response.Error ?? "The service refused the request.");
        return response;
    }
}
