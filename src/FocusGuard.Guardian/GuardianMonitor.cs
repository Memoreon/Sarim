using System.ComponentModel;
using FocusGuard.Core.Enforcement;
using Microsoft.Extensions.Logging;

namespace FocusGuard.Guardian;

public enum ServiceState { Running, Stopped, Paused, Pending, NotInstalled }

public enum GuardianAction { None, Restarted, RestartSuppressed, RestartFailed }

public interface IServiceControl
{
    ServiceState GetState();
    void Start();
}

/// <summary>
/// Restarts FocusGuard.Service when it has been stopped. Respawning is a strict anti-bypass measure,
/// so it never happens in DEBUG builds or while DEV_BYPASS.flag exists (CLAUDE.md §4).
/// </summary>
public sealed class GuardianMonitor(IServiceControl service, ISystemEnvironmentGuard guard, ILogger<GuardianMonitor> logger)
{
    public GuardianAction Check()
    {
        var state = service.GetState();
        if (state != ServiceState.Stopped)
            return GuardianAction.None;

        if (!guard.IsStrictEnforcementAllowed())
        {
            logger.LogDebug("FocusGuard service is stopped; not restarting (DEBUG build or DEV_BYPASS.flag).");
            return GuardianAction.RestartSuppressed;
        }

        try
        {
            service.Start();
            logger.LogWarning("FocusGuard service was stopped; restarted it.");
            return GuardianAction.Restarted;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            logger.LogError(ex, "Failed to restart FocusGuard service.");
            return GuardianAction.RestartFailed;
        }
    }
}
