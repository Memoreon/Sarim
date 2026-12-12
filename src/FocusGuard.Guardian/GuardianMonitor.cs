using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Watchdog;
using Microsoft.Extensions.Logging;

namespace FocusGuard.Guardian;

public enum GuardianAction { None, Restarted, RestartSuppressed, RestartFailed }

/// <summary>
/// Restarts FocusGuard.Service when it has been stopped. Respawning is a strict anti-bypass measure,
/// so it never happens in DEBUG builds or while DEV_BYPASS.flag exists (CLAUDE.md §4).
/// A service whose start type is Disabled is being installed, upgraded or uninstalled by an administrator
/// and is left alone. No failure (SCM unreachable, access denied) ever escapes <see cref="Check"/>.
/// </summary>
public sealed class GuardianMonitor(IServiceControl service, ISystemEnvironmentGuard guard, ILogger<GuardianMonitor> logger)
{
    private int _consecutiveFailures;

    public GuardianAction Check()
    {
        ServiceState state;
        try
        {
            state = service.GetState();
        }
        catch (Exception ex)
        {
            LogFailure(ex, "Could not query the FocusGuard service state.");
            return GuardianAction.None;
        }

        if (state != ServiceState.Stopped)
        {
            _consecutiveFailures = 0;
            return GuardianAction.None;
        }

        if (!guard.IsStrictEnforcementAllowed())
        {
            logger.LogDebug("FocusGuard service is stopped; not restarting (DEBUG build or DEV_BYPASS.flag).");
            return GuardianAction.RestartSuppressed;
        }

        try
        {
            service.Start();
            _consecutiveFailures = 0;
            logger.LogWarning("FocusGuard service was stopped; restarted it.");
            return GuardianAction.Restarted;
        }
        catch (Exception ex)
        {
            LogFailure(ex, "Failed to restart FocusGuard service.");
            return GuardianAction.RestartFailed;
        }
    }

    /// <summary>Logs the first failure and then every 30th, so a persistent problem doesn't flood the event log.</summary>
    private void LogFailure(Exception ex, string message)
    {
        if (_consecutiveFailures++ % 30 == 0)
            logger.LogError(ex, "{Message} (failure #{Count})", message, _consecutiveFailures);
    }
}
