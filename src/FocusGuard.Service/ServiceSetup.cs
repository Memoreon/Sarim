using FocusGuard.Core;
using FocusGuard.Core.Data;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Time;
using FocusGuard.Service.Enforcement;
using FocusGuard.Service.Http;
using FocusGuard.Service.Infrastructure;
using FocusGuard.Service.Ipc;
using FocusGuard.Service.Workers;

namespace FocusGuard.Service;

/// <summary>Bound from the "FocusGuard" configuration section. Relative paths resolve against the content root.</summary>
public sealed class FocusGuardServiceOptions
{
    public const string SectionName = "FocusGuard";

    /// <summary>Defaults to %ProgramData%\FocusGuard.</summary>
    public string? DataDirectory { get; set; }

    /// <summary>Defaults to the real Windows hosts file. appsettings.Development.json points this at a dev copy.</summary>
    public string? HostsFilePath { get; set; }

    public int HttpPort { get; set; } = FocusGuardConstants.HttpPort;
    public string PipeName { get; set; } = FocusGuardConstants.PipeName;
}

public static class ServiceSetup
{
    public static IServiceCollection AddFocusGuardService(this IServiceCollection services, FocusGuardServiceOptions options, string contentRoot)
    {
        string Resolve(string? path, string fallback) =>
            string.IsNullOrWhiteSpace(path) ? fallback : Path.GetFullPath(path, contentRoot);

        var dataDirectory = Resolve(options.DataDirectory, FocusGuardPaths.DataDirectory);
        var hostsPath = Resolve(options.HostsFilePath, HostsFileManager.DefaultPath);

        services.AddSingleton(options);
        services.AddSingleton<ISystemClock, SystemClock>();
        services.AddSingleton(TimeZoneInfo.Local);
        services.AddSingleton<ISystemEnvironmentGuard>(_ => SystemEnvironmentGuard.CreateDefault());

        services.AddSingleton(_ => new FocusGuardDatabase(Path.Combine(dataDirectory, "focusguard.db")));
        services.AddSingleton<BlockListRepository>();
        services.AddSingleton<ScheduleRepository>();
        services.AddSingleton<LockRepository>();
        services.AddSingleton<LogRepository>();

        services.AddSingleton<EnforcementEngine>();
        services.AddSingleton<IEnforcementSnapshotProvider>(sp => sp.GetRequiredService<EnforcementEngine>());

        services.AddSingleton(sp => new HostsFileManager(hostsPath, sp.GetRequiredService<ILogger<HostsFileManager>>()));
        services.AddSingleton<IRegistryStore, WindowsRegistryStore>();
        services.AddSingleton(sp => new DohPolicyManager(sp.GetRequiredService<IRegistryStore>(), Path.Combine(dataDirectory, "doh-backup.json")));
        services.AddSingleton<IProcessController, WindowsProcessController>();
        services.AddSingleton<ProcessTerminator>();

        services.AddSingleton(sp => new HeartbeatTracker(sp.GetRequiredService<ISystemClock>()));
        services.AddSingleton(_ => new AuthTokenStore(Path.Combine(dataDirectory, "auth.token")));
        services.AddSingleton<UnlockChallengeStore>();
        services.AddSingleton<CommandDispatcher>();

        services.AddHostedService<EnforcementWorker>();
        services.AddHostedService<ProcessWorker>();
        services.AddHostedService(sp => new PipeServer(options.PipeName, sp.GetRequiredService<CommandDispatcher>(),
            sp.GetRequiredService<ILogger<PipeServer>>()));

        return services;
    }
}
