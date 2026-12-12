namespace FocusGuard.Core.Enforcement;

/// <summary>
/// Single gate for every destructive system action (CLAUDE.md §4).
/// <list type="bullet">
/// <item><b>Strict</b> (anti-bypass): killing browsers without an extension heartbeat, respawning the
/// service, Task Manager / registry locks. Disabled in DEBUG builds and when DEV_BYPASS.flag exists.</item>
/// <item><b>Basic</b> (the blocking the user configured): hosts entries, DoH policy, terminating
/// blocklisted apps. Disabled only by DEV_BYPASS.flag — the developer's kill switch.</item>
/// </list>
/// </summary>
public interface ISystemEnvironmentGuard
{
    bool IsDebugBuild { get; }
    bool IsDevBypassActive { get; }
    bool IsStrictEnforcementAllowed();
    bool IsBasicEnforcementAllowed();
}

public sealed class SystemEnvironmentGuard(bool isDebugBuild, Func<bool> devBypassFlagExists) : ISystemEnvironmentGuard
{
#if DEBUG
    private const bool CompiledAsDebug = true;
#else
    private const bool CompiledAsDebug = false;
#endif

    public static SystemEnvironmentGuard CreateDefault() =>
        new(CompiledAsDebug, () => File.Exists(FocusGuardPaths.DevBypassFlagPath));

    public bool IsDebugBuild => isDebugBuild;

    /// <summary>Re-checked on every call so creating/deleting the flag takes effect immediately.</summary>
    public bool IsDevBypassActive => devBypassFlagExists();

    public bool IsStrictEnforcementAllowed() => !isDebugBuild && !IsDevBypassActive;

    public bool IsBasicEnforcementAllowed() => !IsDevBypassActive;
}
