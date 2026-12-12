namespace FocusGuard.Core.Enforcement;

/// <param name="Name">Image name including extension, e.g. <c>steam.exe</c>.</param>
/// <param name="Path">Full image path when it could be read, otherwise null.</param>
public sealed record ProcessInfo(int Id, string Name, string? Path);

public sealed class ProcessMatcher
{
    /// <summary>Processes that are never terminated, whatever the blocklists say.</summary>
    public static IReadOnlySet<string> ProtectedProcessNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "system", "idle", "registry", "memory compression", "secure system",
        "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "lsaiso.exe",
        "svchost.exe", "dwm.exe", "explorer.exe", "fontdrvhost.exe", "sihost.exe", "ctfmon.exe",
        "conhost.exe", "taskhostw.exe", "runtimebroker.exe", "searchhost.exe", "startmenuexperiencehost.exe",
        "logonui.exe", "userinit.exe", "spoolsv.exe", "msmpeng.exe", "securityhealthservice.exe",
        "taskmgr.exe", "dotnet.exe",
        "focusguard.service.exe", "focusguard.guardian.exe", "focusguard.ui.exe",
    };

    private readonly HashSet<string> _names;
    private readonly HashSet<string> _paths;

    public ProcessMatcher(IEnumerable<string> executableNames, IEnumerable<string> executablePaths)
    {
        _names = executableNames.Select(NormalizeName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _paths = executablePaths.Select(p => p.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public bool IsBlocked(ProcessInfo process)
    {
        var name = NormalizeName(process.Name);
        if (IsProtected(name))
            return false;

        return _names.Contains(name) || (process.Path is { } path && _paths.Contains(path));
    }

    public static bool IsProtected(string executableName) =>
        ProtectedProcessNames.Contains(executableName.Trim()) || ProtectedProcessNames.Contains(NormalizeName(executableName));

    private static string NormalizeName(string name)
    {
        var trimmed = name.Trim();
        return System.IO.Path.HasExtension(trimmed) ? trimmed : trimmed + ".exe";
    }
}
