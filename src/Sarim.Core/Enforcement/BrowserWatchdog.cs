using Sarim.Core.Time;

namespace Sarim.Core.Enforcement;

/// <summary>
/// Decides which browsers to terminate because their Sarim extension stopped sending heartbeats
/// (extension disabled/removed, or an Incognito window without extension access).
/// <para>
/// Firefox is watched too (SEC-012): the Sarim extension is Chromium-only, so Firefox never sends a heartbeat and is
/// closed after the grace period while strict web blocking is enforcing; otherwise it would bypass every URL-path,
/// keyword and page-title rule.
/// </para>
/// <para>
/// A browser is only judged after it has been seen running — while a web block is active — for the full
/// heartbeat timeout. That grace period lets a freshly launched browser load the extension, and it is
/// measured on monotonic uptime so changing the system clock cannot stretch or skip it.
/// </para>
/// </summary>
public sealed class BrowserWatchdog(ISystemClock clock, HeartbeatTracker heartbeats, TimeSpan? gracePeriod = null)
{
    /// <summary>Executable name → browser name the extension reports in its heartbeat.</summary>
    public static IReadOnlyDictionary<string, string> WatchedExecutables { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["chrome.exe"] = "chrome",
            ["msedge.exe"] = "edge",
            ["brave.exe"] = "brave",
            ["firefox.exe"] = "firefox",
        };

    /// <summary>
    /// Browser names a Sarim extension exists for, so the only names a heartbeat may carry. Firefox has none: a
    /// "firefox" heartbeat could only be forged, and accepting it would keep Firefox open past the watchdog.
    /// </summary>
    public static IReadOnlySet<string> HeartbeatBrowsers { get; } =
        new HashSet<string>(["chrome", "edge", "brave"], StringComparer.Ordinal);

    private readonly long _graceMs =
        (long)(gracePeriod ?? TimeSpan.FromMilliseconds(SarimConstants.ExtensionHeartbeatTimeoutMs)).TotalMilliseconds;

    // Browser name → (boot, uptime) when it was first seen in the current uninterrupted run.
    private readonly Dictionary<string, (string BootId, long UptimeMs)> _firstSeen = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public static string? BrowserForExecutable(string executableName)
    {
        var name = executableName.Trim();
        if (!Path.HasExtension(name)) name += ".exe";
        return WatchedExecutables.TryGetValue(name, out var browser) ? browser : null;
    }

    /// <summary>Returns every process that should be terminated now. Call this about once a second.</summary>
    public IReadOnlyList<ProcessInfo> Evaluate(IReadOnlyList<ProcessInfo> processes, bool webBlockActive, bool strictEnforcementAllowed)
    {
        lock (_gate)
        {
            if (!webBlockActive || !strictEnforcementAllowed)
            {
                _firstSeen.Clear(); // the grace period starts over when a block (re)starts
                return [];
            }

            var running = processes
                .Select(p => (Process: p, Browser: BrowserForExecutable(p.Name)))
                .Where(x => x.Browser is not null)
                .GroupBy(x => x.Browser!, x => x.Process)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var gone in _firstSeen.Keys.Where(b => !running.ContainsKey(b)).ToList())
                _firstSeen.Remove(gone);

            var kill = new List<ProcessInfo>();
            foreach (var (browser, browserProcesses) in running)
            {
                if (!_firstSeen.TryGetValue(browser, out var seen) || seen.BootId != clock.BootId)
                {
                    _firstSeen[browser] = (clock.BootId, clock.UptimeMs);
                    continue;
                }

                if (clock.UptimeMs - seen.UptimeMs < _graceMs || heartbeats.IsAlive(browser))
                    continue;

                kill.AddRange(browserProcesses);
            }

            return kill;
        }
    }
}
