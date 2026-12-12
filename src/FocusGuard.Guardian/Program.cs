using FocusGuard.Core;
using FocusGuard.Core.Enforcement;
using FocusGuard.Guardian;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = FocusGuardConstants.GuardianServiceName);
builder.Services.AddSingleton<ISystemEnvironmentGuard>(_ => SystemEnvironmentGuard.CreateDefault());
builder.Services.AddSingleton<IServiceControl>(_ => new WindowsServiceControl(FocusGuardConstants.ServiceName));
builder.Services.AddSingleton<GuardianMonitor>();
builder.Services.AddHostedService<GuardianWorker>();
builder.Build().Run();

/// <summary>Checks the FocusGuard service every 2 seconds.</summary>
internal sealed class GuardianWorker(GuardianMonitor monitor) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            do { monitor.Check(); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
