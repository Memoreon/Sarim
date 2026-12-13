using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Models;
using Sarim.Core.Time;
using Sarim.Service.Infrastructure;

namespace Sarim.Service.Enforcement;

/// <summary>
/// Terminates Chrome/Edge/Brave/Firefox when a web block is active and the Sarim extension in that browser has
/// not sent a heartbeat within the timeout. Strict enforcement only: never runs in DEBUG builds or when
/// DEV_BYPASS.flag exists (CLAUDE.md §4).
/// </summary>
public sealed class BrowserWatchdogEnforcer(IProcessController processes, ISystemEnvironmentGuard guard, BrowserWatchdog watchdog,
    LogRepository logs, ISystemClock clock, ILogger<BrowserWatchdogEnforcer> logger)
{
    public async Task<IReadOnlyList<ProcessInfo>> SweepAsync(ActiveRuleSet rules, CancellationToken ct)
    {
        var armed = rules.WebBlockActive && guard.IsStrictEnforcementAllowed();
        var snapshot = armed ? processes.GetProcesses() : [];
        var targets = watchdog.Evaluate(snapshot, armed, armed);
        if (targets.Count == 0)
            return [];

        // The process behind each id must still be the same browser when the kill handle is opened (SEC-009).
        var killed = targets.Where(p => processes.TryKill(p.Id, current =>
            BrowserWatchdog.BrowserForExecutable(current.Name) is { } browser &&
            browser == BrowserWatchdog.BrowserForExecutable(p.Name))).ToList();
        foreach (var group in killed.GroupBy(p => BrowserWatchdog.BrowserForExecutable(p.Name)))
        {
            logger.LogWarning("Terminated {Browser} ({Count} processes): no Sarim extension heartbeat.", group.Key, group.Count());
            await logs.AddAsync(new LogEntry
            {
                Kind = LogKind.Block,
                Category = "browser",
                Detail = $"{group.Key}: no extension heartbeat",
                TimestampUtc = clock.UtcNow,
            }, ct);
        }

        return killed;
    }
}
