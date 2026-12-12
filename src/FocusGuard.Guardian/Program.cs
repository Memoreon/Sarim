using FocusGuard.Core;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Watchdog;
using FocusGuard.Guardian;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = FocusGuardConstants.GuardianServiceName);
builder.Services.AddSingleton<ISystemEnvironmentGuard>(_ => SystemEnvironmentGuard.CreateDefault());
builder.Services.AddSingleton<IServiceControl>(_ => new WindowsServiceControl(FocusGuardConstants.ServiceName));
builder.Services.AddSingleton<GuardianMonitor>();
builder.Services.AddHostedService<GuardianWorker>();
builder.Build().Run();

/// <summary>
/// Checks the FocusGuard service every 2 seconds. The loop never ends because of an exception: a crashed
/// Guardian would silently drop the service's protection against being stopped.
/// </summary>
internal sealed class GuardianWorker(GuardianMonitor monitor, ILogger<GuardianWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            do
            {
                try
                {
                    monitor.Check();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Guardian check failed.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
