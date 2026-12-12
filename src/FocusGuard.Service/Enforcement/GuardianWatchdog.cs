using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Watchdog;

namespace FocusGuard.Service.Enforcement;

/// <summary>
/// The service half of the mutual watchdog. FocusGuard.Guardian restarts this service; this restarts the Guardian,
/// but only while a lock is enforcing and strict enforcement is allowed (never in DEBUG / DEV_BYPASS.flag).
/// A Guardian whose start type is Disabled is being installed or removed by an administrator and is left alone,
/// so install/uninstall never turns into the two services fighting each other.
/// </summary>
public sealed class GuardianWatchdog(IServiceControl guardian, ISystemEnvironmentGuard guard, ILogger<GuardianWatchdog> logger)
{
    private int _failures;

    public WatchdogAction Check(bool lockEnforcing)
    {
        ServiceState state;
        try
        {
            state = guardian.GetState();
        }
        catch (Exception ex)
        {
            LogFailure(ex, "Could not query the Guardian service.");
            return WatchdogAction.None;
        }

        if (state != ServiceState.Stopped)
            return WatchdogAction.None;
        if (!lockEnforcing)
            return WatchdogAction.NotRequired;
        if (!guard.IsStrictEnforcementAllowed())
            return WatchdogAction.RestartSuppressed;

        try
        {
            guardian.Start();
            _failures = 0;
            logger.LogWarning("FocusGuard Guardian was stopped during an active lock; restarted it.");
            return WatchdogAction.Restarted;
        }
        catch (Exception ex)
        {
            LogFailure(ex, "Failed to restart the Guardian service.");
            return WatchdogAction.RestartFailed;
        }
    }

    private void LogFailure(Exception ex, string message)
    {
        if (_failures++ % 30 == 0)
            logger.LogError(ex, "{Message} (failure #{Count})", message, _failures);
    }
}
