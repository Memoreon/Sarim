using FocusGuard.Service.Enforcement;

namespace FocusGuard.Service.Workers;

/// <summary>Every 5 seconds: make sure the Guardian is running while a lock is enforcing.</summary>
public sealed class GuardianWatchdogWorker(GuardianWatchdog watchdog, IEnforcementSnapshotProvider snapshots, ILogger<GuardianWatchdogWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    watchdog.Check(snapshots.Current.AnyLockEnforcing);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Guardian watchdog check failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
