using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Models;
using Sarim.Core.Time;
using Sarim.Service.Infrastructure;

namespace Sarim.Service.Enforcement;

/// <summary>
/// SEC-014: enforces a Workstation Lock from the session 0 service itself, so killing or suspending
/// Sarim.UI.exe (which only locks the desktop as a fast UX layer) can't bypass it. Every connected,
/// signed-in interactive session is disconnected via WTSDisconnectSession while the lock is enforcing.
/// Strict enforcement only: never in DEBUG builds or when DEV_BYPASS.flag exists (CLAUDE.md §4).
/// </summary>
public sealed class WorkstationLockEnforcer(IInteractiveSessionControl sessions, ISystemEnvironmentGuard guard, LogRepository logs,
    ISystemClock clock, ILogger<WorkstationLockEnforcer> logger)
{
    public async Task<IReadOnlyList<int>> SweepAsync(ActiveRuleSet rules, CancellationToken ct)
    {
        if (!rules.WorkstationLockActive || !guard.IsStrictEnforcementAllowed())
            return [];

        var disconnected = new List<int>();
        foreach (var sessionId in sessions.GetActiveInteractiveSessionIds())
        {
            if (sessionId <= 0)
                continue;

            if (sessions.Disconnect(sessionId))
                disconnected.Add(sessionId);
            else
                logger.LogDebug("Could not disconnect session {SessionId}.", sessionId);
        }

        if (disconnected.Count == 0)
            return disconnected;

        var detail = $"Workstation Lock: disconnected session(s) {string.Join(", ", disconnected)}";
        logger.LogWarning("{Detail}.", detail);
        await logs.AddAsync(new LogEntry
        {
            Kind = LogKind.Block,
            Category = "workstation",
            Detail = detail,
            TimestampUtc = clock.UtcNow,
        }, ct);

        return disconnected;
    }
}
