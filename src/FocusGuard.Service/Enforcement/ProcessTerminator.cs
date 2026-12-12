using FocusGuard.Core.Data;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;
using FocusGuard.Service.Infrastructure;

namespace FocusGuard.Service.Enforcement;

/// <summary>Terminates running processes that match the active app blocklists.</summary>
public sealed class ProcessTerminator(IProcessController processes, ISystemEnvironmentGuard guard, LogRepository logs,
    ISystemClock clock, ILogger<ProcessTerminator> logger)
{
    public async Task<IReadOnlyList<ProcessInfo>> SweepAsync(ActiveRuleSet rules, CancellationToken ct)
    {
        if (!rules.AppBlockActive || !guard.IsBasicEnforcementAllowed())
            return [];

        var matcher = new ProcessMatcher(rules.ExecutableNames, rules.ExecutablePaths);
        var ownId = Environment.ProcessId;
        var killed = new List<ProcessInfo>();

        foreach (var process in processes.GetProcesses())
        {
            if (process.Id == ownId || !matcher.IsBlocked(process))
                continue;

            if (!processes.TryKill(process.Id))
            {
                logger.LogDebug("Could not terminate {Name} ({Pid}).", process.Name, process.Id);
                continue;
            }

            killed.Add(process);
            logger.LogInformation("Terminated blocked app {Name} ({Pid}).", process.Name, process.Id);
            await logs.AddAsync(new LogEntry
            {
                Kind = LogKind.Block,
                Category = "app",
                Detail = process.Path ?? process.Name,
                TimestampUtc = clock.UtcNow,
            }, ct);
        }

        return killed;
    }
}
