using FocusGuard.Core.Data;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;
using FocusGuard.Service.Infrastructure;

namespace FocusGuard.Service.Enforcement;

/// <summary>
/// Terminates Chrome/Edge/Brave when a web block is active and the FocusGuard extension in that browser has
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

        var killed = targets.Where(p => processes.TryKill(p.Id)).ToList();
        foreach (var group in killed.GroupBy(p => BrowserWatchdog.BrowserForExecutable(p.Name)))
        {
            logger.LogWarning("Terminated {Browser} ({Count} processes): no FocusGuard extension heartbeat.", group.Key, group.Count());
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
