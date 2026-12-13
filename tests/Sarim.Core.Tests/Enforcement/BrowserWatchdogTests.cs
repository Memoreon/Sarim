using Sarim.Core.Enforcement;
using Sarim.Core.Tests.TestDoubles;

namespace Sarim.Core.Tests.Enforcement;

public sealed class BrowserWatchdogTests
{
    private readonly FakeClock _clock = new();
    private readonly HeartbeatTracker _tracker;
    private readonly BrowserWatchdog _watchdog;

    public BrowserWatchdogTests()
    {
        _tracker = new HeartbeatTracker(_clock);
        _watchdog = new BrowserWatchdog(_clock, _tracker);
    }

    private static readonly ProcessInfo ChromeMain = new(100, "chrome.exe", @"c:\program files\google\chrome\application\chrome.exe");
    private static readonly ProcessInfo ChromeRenderer = new(101, "chrome.exe", null);
    private static readonly ProcessInfo Edge = new(200, "msedge.exe", null);
    private static readonly ProcessInfo Brave = new(300, "brave.exe", null);
    private static readonly ProcessInfo Notepad = new(400, "notepad.exe", null);
    private static readonly ProcessInfo WebView = new(500, "msedgewebview2.exe", null);

    private IReadOnlyList<ProcessInfo> Evaluate(params ProcessInfo[] processes) =>
        _watchdog.Evaluate(processes, webBlockActive: true, strictEnforcementAllowed: true);

    [Theory]
    [InlineData("chrome.exe", "chrome")]
    [InlineData("MSEDGE.EXE", "edge")]
    [InlineData("brave.exe", "brave")]
    [InlineData("FireFox.exe", "firefox")]
    [InlineData("chrome", "chrome")]
    public void Maps_watched_executables_to_heartbeat_browser_names(string exe, string browser)
    {
        Assert.Equal(browser, BrowserWatchdog.BrowserForExecutable(exe));
    }

    [Theory]
    [InlineData("msedgewebview2.exe")]
    [InlineData("firefox-bin.exe")]
    [InlineData("notepad.exe")]
    public void Ignores_executables_that_are_not_watched(string exe)
    {
        Assert.Null(BrowserWatchdog.BrowserForExecutable(exe));
    }

    [Fact]
    public void Firefox_is_closed_after_the_grace_period_because_it_cannot_run_the_extension()
    {
        var firefox = new ProcessInfo(600, "firefox.exe", null);
        var chromeAlive = ChromeMain;
        Evaluate(chromeAlive, firefox);
        _clock.Advance(TimeSpan.FromSeconds(6));
        _tracker.Record("chrome");

        Assert.Equal([firefox], Evaluate(chromeAlive, firefox));
    }

    [Fact]
    public void Every_heartbeat_browser_is_watched_but_Firefox_cannot_send_heartbeats()
    {
        Assert.Subset(BrowserWatchdog.WatchedExecutables.Values.ToHashSet(), BrowserWatchdog.HeartbeatBrowsers.ToHashSet());
        Assert.DoesNotContain("firefox", BrowserWatchdog.HeartbeatBrowsers);
    }

    [Fact]
    public void Firefox_is_left_alone_without_strict_enforcement()
    {
        var firefox = new ProcessInfo(600, "firefox.exe", null);
        _watchdog.Evaluate([firefox], webBlockActive: true, strictEnforcementAllowed: false);
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Empty(_watchdog.Evaluate([firefox], webBlockActive: true, strictEnforcementAllowed: false));
    }

    [Fact]
    public void Newly_seen_browser_gets_a_grace_period_before_being_killed()
    {
        Assert.Empty(Evaluate(ChromeMain));

        _clock.Advance(TimeSpan.FromSeconds(5.9));
        Assert.Empty(Evaluate(ChromeMain));
    }

    [Fact]
    public void Browser_without_heartbeat_for_six_seconds_is_killed_including_all_its_processes()
    {
        Evaluate(ChromeMain, ChromeRenderer, Notepad);
        _clock.Advance(TimeSpan.FromSeconds(6));

        var kill = Evaluate(ChromeMain, ChromeRenderer, Notepad);

        Assert.Equal([100, 101], kill.Select(p => p.Id).Order());
    }

    [Fact]
    public void Browser_with_fresh_heartbeat_is_left_alone()
    {
        Evaluate(ChromeMain);
        for (var i = 0; i < 10; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(2));
            _tracker.Record("chrome");
            Assert.Empty(Evaluate(ChromeMain));
        }
    }

    [Fact]
    public void Stale_heartbeat_gets_browser_killed()
    {
        Evaluate(ChromeMain);
        _tracker.Record("chrome");
        _clock.Advance(TimeSpan.FromSeconds(6));

        Assert.Single(Evaluate(ChromeMain));
    }

    [Fact]
    public void Heartbeats_are_tracked_per_browser()
    {
        Evaluate(ChromeMain, Edge, Brave);
        _clock.Advance(TimeSpan.FromSeconds(7));
        _tracker.Record("edge");

        var kill = Evaluate(ChromeMain, Edge, Brave);

        Assert.Equal([100, 300], kill.Select(p => p.Id).Order());
    }

    [Fact]
    public void Nothing_is_killed_when_no_web_block_is_active()
    {
        _watchdog.Evaluate([ChromeMain], webBlockActive: false, strictEnforcementAllowed: true);
        _clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Empty(_watchdog.Evaluate([ChromeMain], webBlockActive: false, strictEnforcementAllowed: true));
    }

    [Fact]
    public void Nothing_is_killed_when_strict_enforcement_is_not_allowed()
    {
        _watchdog.Evaluate([ChromeMain], webBlockActive: true, strictEnforcementAllowed: false);
        _clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Empty(_watchdog.Evaluate([ChromeMain], webBlockActive: true, strictEnforcementAllowed: false));
    }

    [Fact]
    public void Grace_period_restarts_when_a_web_block_starts()
    {
        // Browser has been running for a long time without the extension, then a block begins.
        _watchdog.Evaluate([ChromeMain], webBlockActive: false, strictEnforcementAllowed: true);
        _clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Empty(Evaluate(ChromeMain));
        _clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Empty(Evaluate(ChromeMain));
        _clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Single(Evaluate(ChromeMain));
    }

    [Fact]
    public void Grace_period_restarts_after_the_browser_was_closed()
    {
        Evaluate(ChromeMain);
        _clock.Advance(TimeSpan.FromSeconds(4));
        Evaluate(Notepad); // chrome gone
        _clock.Advance(TimeSpan.FromSeconds(4));

        Assert.Empty(Evaluate(ChromeMain));
    }

    [Fact]
    public void Grace_period_is_measured_on_uptime_so_clock_changes_do_not_matter()
    {
        Evaluate(ChromeMain);
        _clock.SetWallClock(_clock.UtcNow.AddHours(-3));
        _clock.AdvanceUptimeOnly(TimeSpan.FromSeconds(6));

        Assert.Single(Evaluate(ChromeMain));
    }

    [Fact]
    public void Unrelated_processes_are_never_returned()
    {
        Evaluate(Notepad, WebView);
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Empty(Evaluate(Notepad, WebView));
    }
}
