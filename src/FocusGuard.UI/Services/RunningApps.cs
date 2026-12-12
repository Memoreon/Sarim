using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace FocusGuard.UI.Services;

public sealed record RunningApp(string ExecutableName, string Path, string WindowTitle, bool HasWindow);

/// <summary>Lists running programs the user could block, one entry per executable file.</summary>
public static class RunningApps
{
    private static readonly string WindowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly HashSet<string> NeverOffer = new(StringComparer.OrdinalIgnoreCase)
    {
        "FocusGuard.UI.exe", "FocusGuard.Service.exe", "FocusGuard.Guardian.exe", "explorer.exe",
    };

    public static IReadOnlyList<RunningApp> Snapshot()
    {
        var apps = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId) continue;
                    var path = process.MainModule?.FileName;
                    if (string.IsNullOrEmpty(path) || path.StartsWith(WindowsDirectory, StringComparison.OrdinalIgnoreCase)) continue;

                    var name = System.IO.Path.GetFileName(path);
                    if (NeverOffer.Contains(name)) continue;

                    var title = process.MainWindowTitle;
                    var hasWindow = process.MainWindowHandle != IntPtr.Zero;
                    if (apps.TryGetValue(path, out var existing) && (existing.HasWindow || !hasWindow)) continue;
                    apps[path] = new RunningApp(name, path, title, hasWindow);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
                {
                    // Elevated or exited processes can't be inspected from a normal user session; skip them.
                }
            }
        }
        return apps.Values.OrderByDescending(a => a.HasWindow).ThenBy(a => a.ExecutableName, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
