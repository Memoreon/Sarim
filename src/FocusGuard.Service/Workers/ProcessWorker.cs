using FocusGuard.Service.Enforcement;

namespace FocusGuard.Service.Workers;

/// <summary>
/// Every second: terminates blocklisted apps, then runs the browser watchdog (browsers whose extension
/// stopped sending heartbeats during a web block).
/// </summary>
public sealed class ProcessWorker(EnforcementEngine engine, ProcessTerminator terminator, BrowserWatchdogEnforcer browserWatchdog,
    ILogger<ProcessWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var rules = engine.Current.Rules;
                try
                {
                    await terminator.SweepAsync(rules, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Process sweep failed.");
                }

                try
                {
                    await browserWatchdog.SweepAsync(rules, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Browser watchdog sweep failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
