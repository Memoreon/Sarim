using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Ipc;
using Sarim.Core.Locking;
using Sarim.Core.Models;
using Sarim.Core.Time;
using Sarim.Service.Enforcement;
using Sarim.Service.Infrastructure;

namespace Sarim.Service.Workers;

/// <summary>
/// Every second: re-evaluate locks/schedules. When the enforced state changes — and every 3 seconds regardless —
/// verify the hosts file, DoH policies and (strict locks only) the Task Manager policy, repairing and logging any
/// tampering.
/// <para>Cleanup guarantees:</para>
/// <list type="bullet">
/// <item>Lock expires → the next tick restores DoH values and removes DisableTaskMgr.</item>
/// <item>Startup with no enforcing lock (e.g. after a crash) → the first tick does the same, from the backup files.</item>
/// <item>Clean stop → DisableTaskMgr is always removed. Hosts entries and DoH policy are removed only if no lock is
/// enforcing; otherwise they stay (fail closed), because stopping the service must not lift a web block.</item>
/// </list>
/// A locked database (antivirus, backup) never stops enforcement: the last good snapshot and settings are reused.
/// </summary>
public sealed class EnforcementWorker(EnforcementEngine engine, HostsFileManager hosts, DohPolicyManager doh, BrowserGuestModePolicyManager guestMode,
    TaskManagerPolicyManager taskManager, LockStateMarker lockState, SettingsRepository settings, ISystemEnvironmentGuard guard,
    LogRepository logs, ISystemClock clock, ILogger<EnforcementWorker> logger) : BackgroundService
{
    private const long IntegrityIntervalMs = 3_000;

    private readonly HashSet<string> _failingAreas = [];
    private IReadOnlyList<string>? _appliedDomains;
    private bool? _lastWebBlock;
    private bool? _lastTaskManagerWanted;
    private long _lastIntegrityCheck = long.MinValue;
    private ServiceSettings _settings = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Enforcement tick failed.");
            }
        }
        while (await WaitQuietly(timer, stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        TryRegistry("taskmgr", () => taskManager.Restore());

        if (engine.Current.AnyLockEnforcing && guard.IsBasicEnforcementAllowed())
        {
            logger.LogWarning("Service stopping while a lock is enforcing; leaving hosts and DoH policies in place.");
            return;
        }

        await hosts.EnsureAsync([], CancellationToken.None);
        TryRegistry("doh", doh.Restore);
        TryRegistry("guest-mode", guestMode.Restore);
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var snapshot = await RefreshSnapshotAsync(ct);
        UpdateLockStateMarker(snapshot);

        var basicAllowed = guard.IsBasicEnforcementAllowed();
        IReadOnlyList<string> domains = basicAllowed ? snapshot.Rules.Domains : [];
        var webBlockActive = basicAllowed && snapshot.Rules.WebBlockActive;

        var domainsChanged = _appliedDomains is null || !_appliedDomains.SequenceEqual(domains);
        var stateChanged = domainsChanged || _lastWebBlock != webBlockActive
                           || _lastTaskManagerWanted != WantsTaskManagerLock(snapshot, _settings);
        var integrityDue = clock.UptimeMs - _lastIntegrityCheck >= IntegrityIntervalMs;
        if (!stateChanged && !integrityDue)
            return;

        _lastIntegrityCheck = clock.UptimeMs;
        await RefreshSettingsAsync(ct);

        var result = await hosts.EnsureAsync(domains, ct);
        if (result == HostsUpdateResult.Updated && !domainsChanged && domains.Count > 0)
            await LogTamperAsync("hosts", "Hosts file was modified externally; Sarim entries restored.", ct);
        if (result != HostsUpdateResult.Failed)
            _appliedDomains = domains;

        _lastWebBlock = webBlockActive;
        await EnforceDohAsync(webBlockActive && _settings.DohEnforcementEnabled, ct);
        await EnforceGuestModeAsync(webBlockActive && guard.IsStrictEnforcementAllowed(), ct);

        var taskManagerWanted = WantsTaskManagerLock(snapshot, _settings);
        _lastTaskManagerWanted = taskManagerWanted;
        await EnforceTaskManagerAsync(taskManagerWanted, ct);
    }

    /// <summary>Strict lock session only: strict enforcement allowed (Release, no DEV_BYPASS.flag), a lock enforcing, setting on.</summary>
    private bool WantsTaskManagerLock(EnforcementSnapshot snapshot, ServiceSettings current) =>
        current.TaskManagerLockEnabled && snapshot.AnyLockEnforcing && guard.IsStrictEnforcementAllowed();

    private async Task EnforceDohAsync(bool wanted, CancellationToken ct)
    {
        if (wanted)
        {
            var wasApplied = doh.IsApplied;
            var repaired = false;
            TryRegistry("doh", () => repaired = doh.Apply());
            if (wasApplied && repaired)
                await LogTamperAsync("doh", "Browser DNS-over-HTTPS policy was changed; restored.", ct);
        }
        else if (doh.IsApplied)
        {
            TryRegistry("doh", doh.Restore);
        }
    }

    /// <summary>
    /// Strict web blocking only (Release, no DEV_BYPASS.flag): a Chromium Guest window runs without the Sarim extension,
    /// so Guest mode is switched off by policy for as long as the browser watchdog is armed (SEC-017).
    /// </summary>
    private async Task EnforceGuestModeAsync(bool wanted, CancellationToken ct)
    {
        if (wanted)
        {
            var wasApplied = guestMode.IsApplied;
            var repaired = false;
            TryRegistry("guest-mode", () => repaired = guestMode.Apply());
            if (wasApplied && repaired)
                await LogTamperAsync("guest-mode", "Browser Guest mode policy was changed; restored.", ct);
        }
        else if (guestMode.IsApplied)
        {
            TryRegistry("guest-mode", guestMode.Restore);
        }
    }

    private async Task EnforceTaskManagerAsync(bool wanted, CancellationToken ct)
    {
        if (wanted)
        {
            var wasApplied = taskManager.HasPendingRestore;
            var changed = false;
            TryRegistry("taskmgr", () => changed = taskManager.Apply());
            if (changed && !wasApplied)
                logger.LogInformation("Task Manager disabled for signed-in users while the lock is enforcing.");
            else if (changed)
                await LogTamperAsync("taskmgr", "Task Manager policy was missing for a signed-in user; re-applied.", ct);
        }
        else if (taskManager.HasPendingRestore)
        {
            var pending = 0;
            TryRegistry("taskmgr", () => pending = taskManager.Restore());
            if (pending > 0)
                logger.LogInformation("{Count} signed-out user(s) still have Task Manager disabled; it is restored when they sign in.", pending);
        }
    }

    private async Task<EnforcementSnapshot> RefreshSnapshotAsync(CancellationToken ct)
    {
        try
        {
            var snapshot = await engine.RefreshAsync(ct);
            Recovered("database");
            return snapshot;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Failed("database", ex, "Could not read the database; enforcing the last known state.");
            return engine.Current;
        }
    }

    private async Task RefreshSettingsAsync(CancellationToken ct)
    {
        try
        {
            _settings = await settings.GetAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Failed("settings", ex, "Could not read service settings; using the last known values.");
        }
    }

    private void UpdateLockStateMarker(EnforcementSnapshot snapshot)
    {
        try
        {
            lockState.Update(snapshot.Locks.Select(LockSummary.From).ToList(), clock.UtcNow);
            Recovered("lockstate");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed("lockstate", ex, "Could not write lock-state.json.");
        }
    }

    private void TryRegistry(string area, Action action)
    {
        try
        {
            action();
            Recovered(area);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or AggregateException)
        {
            Failed(area, ex, $"Could not update the {area} registry policy (requires LocalSystem/Administrator).");
        }
    }

    /// <summary>Logs a failing area once until it recovers, so a persistent lock on a file doesn't flood the log.</summary>
    private void Failed(string area, Exception ex, string message)
    {
        if (_failingAreas.Add(area))
            logger.LogError(ex, "{Message}", message);
    }

    private void Recovered(string area)
    {
        if (_failingAreas.Remove(area))
            logger.LogInformation("{Area} recovered.", area);
    }

    private async Task LogTamperAsync(string category, string detail, CancellationToken ct)
    {
        logger.LogWarning("{Detail}", detail);
        try
        {
            await logs.AddAsync(new LogEntry { Kind = LogKind.Tamper, Category = category, Detail = detail, TimestampUtc = clock.UtcNow }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Failed("logs", ex, "Could not write to the activity log.");
        }
    }

    private static async Task<bool> WaitQuietly(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
