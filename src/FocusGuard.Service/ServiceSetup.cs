using FocusGuard.Core;
using FocusGuard.Core.Data;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Http;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Time;
using FocusGuard.Core.Watchdog;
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

    /// <summary>
    /// Writes the extension auth token to the HKLM browser policy keys so the extension can read it via
    /// chrome.storage.managed. Needs admin rights; appsettings.Development.json turns it off.
    /// </summary>
    public bool PublishExtensionPolicy { get; set; } = true;
}

public static class ServiceSetup
{
    public static string ResolveDataDirectory(FocusGuardServiceOptions options, string contentRoot) =>
        Resolve(options.DataDirectory, FocusGuardPaths.DataDirectory, contentRoot);

    private static string Resolve(string? path, string fallback, string contentRoot) =>
        string.IsNullOrWhiteSpace(path) ? fallback : Path.GetFullPath(path, contentRoot);

    public static IServiceCollection AddFocusGuardService(this IServiceCollection services, FocusGuardServiceOptions options, string contentRoot)
    {
        var dataDirectory = ResolveDataDirectory(options, contentRoot);
        var hostsPath = Resolve(options.HostsFilePath, HostsFileManager.DefaultPath, contentRoot);

        services.AddSingleton(options);
        services.AddSingleton<ISystemClock, SystemClock>();
        services.AddSingleton(TimeZoneInfo.Local);
        services.AddSingleton<ISystemEnvironmentGuard>(_ => SystemEnvironmentGuard.CreateDefault());

        services.AddSingleton(_ => new FocusGuardDatabase(Path.Combine(dataDirectory, "focusguard.db")));
        services.AddSingleton<BlockListRepository>();
        services.AddSingleton<ScheduleRepository>();
        services.AddSingleton<LockRepository>();
        services.AddSingleton<LogRepository>();
        services.AddSingleton<SettingsRepository>();

        services.AddSingleton<EnforcementEngine>();
        services.AddSingleton<IEnforcementSnapshotProvider>(sp => sp.GetRequiredService<EnforcementEngine>());

        services.AddSingleton(sp => new HostsFileManager(hostsPath, sp.GetRequiredService<ILogger<HostsFileManager>>()));
        services.AddSingleton<IRegistryStore, WindowsRegistryStore>();
        services.AddSingleton(sp => new DohPolicyManager(sp.GetRequiredService<IRegistryStore>(), Path.Combine(dataDirectory, "doh-backup.json")));
        services.AddSingleton<IUserHiveRegistry, WindowsUserHiveRegistry>();
        services.AddSingleton(sp => new TaskManagerPolicyManager(sp.GetRequiredService<IUserHiveRegistry>(), Path.Combine(dataDirectory, "taskmgr-backup.json")));
        services.AddSingleton(_ => new LockStateMarker(Path.Combine(dataDirectory, "lock-state.json")));
        services.AddSingleton(sp => new GuardianWatchdog(new WindowsServiceControl(FocusGuardConstants.GuardianServiceName),
            sp.GetRequiredService<ISystemEnvironmentGuard>(), sp.GetRequiredService<ILogger<GuardianWatchdog>>()));
        services.AddSingleton<IProcessController, WindowsProcessController>();
        services.AddSingleton<ProcessTerminator>();
        services.AddSingleton(sp => new BrowserWatchdog(sp.GetRequiredService<ISystemClock>(), sp.GetRequiredService<HeartbeatTracker>()));
        services.AddSingleton<BrowserWatchdogEnforcer>();
        services.AddSingleton(sp => new ExtensionPolicyPublisher(sp.GetRequiredService<IRegistryStore>()));

        services.AddSingleton(sp => new HeartbeatTracker(sp.GetRequiredService<ISystemClock>()));
        services.AddSingleton(_ => new AuthTokenStore(Path.Combine(dataDirectory, "auth.token")));
        services.AddSingleton<UnlockChallengeStore>();
        services.AddSingleton<CommandDispatcher>();

        services.AddHostedService<EnforcementWorker>();
        services.AddHostedService<ProcessWorker>();
        services.AddHostedService<GuardianWatchdogWorker>();
        services.AddHostedService(sp => new PipeServer(options.PipeName, sp.GetRequiredService<CommandDispatcher>(),
            sp.GetRequiredService<ILogger<PipeServer>>()));

        return services;
    }
}
