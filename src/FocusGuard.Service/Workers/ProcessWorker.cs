using FocusGuard.Service.Enforcement;

namespace FocusGuard.Service.Workers;

/// <summary>Scans running processes every second and terminates blocklisted apps.</summary>
public sealed class ProcessWorker(EnforcementEngine engine, ProcessTerminator terminator, ILogger<ProcessWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await terminator.SweepAsync(engine.Current.Rules, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Process sweep failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
