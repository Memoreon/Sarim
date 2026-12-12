using FocusGuard.Core.Data;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;
using FocusGuard.Service.Enforcement;
using FocusGuard.Service.Infrastructure;

namespace FocusGuard.Service.Workers;

/// <summary>
/// Every second: re-evaluate locks/schedules. When the blocked domain set changes — and every 3 seconds
/// regardless — verify the hosts file and DoH policies, repairing and logging any tampering.
/// On shutdown, blocks are cleaned up only if no lock is enforcing (otherwise they stay: fail closed).
/// </summary>
public sealed class EnforcementWorker(EnforcementEngine engine, HostsFileManager hosts, DohPolicyManager doh,
    SettingsRepository settings, ISystemEnvironmentGuard guard, LogRepository logs, ISystemClock clock, ILogger<EnforcementWorker> logger) : BackgroundService
{
    private const long IntegrityIntervalMs = 3_000;

    private IReadOnlyList<string>? _appliedDomains;
    private long _lastIntegrityCheck = long.MinValue;
    private bool _registryErrorLogged;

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

        if (engine.Current.AnyLockEnforcing && guard.IsBasicEnforcementAllowed())
        {
            logger.LogWarning("Service stopping while a lock is enforcing; leaving hosts and DoH policies in place.");
            return;
        }

        await hosts.EnsureAsync([], CancellationToken.None);
        TryRegistry(doh.Restore);
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var snapshot = await engine.RefreshAsync(ct);
        var basicAllowed = guard.IsBasicEnforcementAllowed();
        IReadOnlyList<string> domains = basicAllowed ? snapshot.Rules.Domains : [];

        var domainsChanged = _appliedDomains is null || !_appliedDomains.SequenceEqual(domains);
        var integrityDue = clock.UptimeMs - _lastIntegrityCheck >= IntegrityIntervalMs;
        if (!domainsChanged && !integrityDue)
            return;

        _lastIntegrityCheck = clock.UptimeMs;

        var result = await hosts.EnsureAsync(domains, ct);
        if (result == HostsUpdateResult.Updated && !domainsChanged && domains.Count > 0)
            await LogTamperAsync("hosts", "Hosts file was modified externally; FocusGuard entries restored.", ct);
        if (result != HostsUpdateResult.Failed)
            _appliedDomains = domains;

        var webBlockActive = basicAllowed && snapshot.Rules.WebBlockActive;
        if (webBlockActive && (await settings.GetAsync(ct)).DohEnforcementEnabled)
        {
            var wasApplied = doh.IsApplied;
            var repaired = false;
            TryRegistry(() => repaired = doh.Apply());
            if (wasApplied && repaired)
                await LogTamperAsync("doh", "Browser DNS-over-HTTPS policy was changed; restored.", ct);
        }
        else if (doh.IsApplied)
        {
            TryRegistry(doh.Restore);
        }
    }

    private void TryRegistry(Action action)
    {
        try
        {
            action();
            _registryErrorLogged = false;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            if (_registryErrorLogged) return;
            _registryErrorLogged = true;
            logger.LogError(ex, "Could not update browser DoH policies (requires LocalSystem/Administrator).");
        }
    }

    private Task LogTamperAsync(string category, string detail, CancellationToken ct)
    {
        logger.LogWarning("{Detail}", detail);
        return logs.AddAsync(new LogEntry { Kind = LogKind.Tamper, Category = category, Detail = detail, TimestampUtc = clock.UtcNow }, ct);
    }

    private static async Task<bool> WaitQuietly(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
