using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Models;
using Sarim.Core.Tests.Data;
using Sarim.Core.Tests.TestDoubles;
using Sarim.Service.Enforcement;
using Microsoft.Extensions.Logging.Abstractions;

namespace Sarim.Core.Tests.Service;

public sealed class BrowserWatchdogEnforcerTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new();
    private readonly FakeProcessController _processes = new();
    private readonly FakeGuard _guard = new();
    private HeartbeatTracker _tracker = null!;
    private BrowserWatchdogEnforcer _enforcer = null!;

    private static readonly ActiveRuleSet WebBlock = ActiveRuleSet.Empty with { Domains = ["reddit.com"] };
    private static readonly ActiveRuleSet AppOnlyBlock = ActiveRuleSet.Empty with { ExecutableNames = ["steam.exe"] };

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _tracker = new HeartbeatTracker(_clock);
        _enforcer = new BrowserWatchdogEnforcer(_processes, _guard, new BrowserWatchdog(_clock, _tracker),
            new LogRepository(Db), _clock, NullLogger<BrowserWatchdogEnforcer>.Instance);
    }

    private async Task<IReadOnlyList<ProcessInfo>> SweepAfter(TimeSpan delay, ActiveRuleSet rules)
    {
        await _enforcer.SweepAsync(rules, CancellationToken.None);
        _clock.Advance(delay);
        return await _enforcer.SweepAsync(rules, CancellationToken.None);
    }

    [Fact]
    public async Task Kills_browser_without_heartbeat_and_logs_it()
    {
        _processes.Running.AddRange([new ProcessInfo(1, "brave.exe", null), new ProcessInfo(2, "brave.exe", null)]);

        var killed = await SweepAfter(TimeSpan.FromSeconds(6), WebBlock);

        Assert.Equal([1, 2], killed.Select(p => p.Id).Order());
        Assert.Equal([1, 2], _processes.Killed.Order());
        var log = Assert.Single(await new LogRepository(Db).GetRecentAsync(10));
        Assert.Equal(LogKind.Block, log.Kind);
        Assert.Equal("browser", log.Category);
        Assert.Contains("brave", log.Detail);
    }

    [Fact]
    public async Task Leaves_browser_with_heartbeat_alone()
    {
        _processes.Running.Add(new ProcessInfo(1, "chrome.exe", null));
        await _enforcer.SweepAsync(WebBlock, CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(5));
        _tracker.Record("chrome");
        _clock.Advance(TimeSpan.FromSeconds(3));

        Assert.Empty(await _enforcer.SweepAsync(WebBlock, CancellationToken.None));
    }

    [Fact]
    public async Task Never_kills_in_debug_or_dev_bypass_mode()
    {
        _guard.Strict = false;
        _processes.Running.Add(new ProcessInfo(1, "chrome.exe", null));

        Assert.Empty(await SweepAfter(TimeSpan.FromMinutes(1), WebBlock));
        Assert.Empty(_processes.Killed);
        Assert.Equal(0, _processes.ListCalls);
    }

    [Fact]
    public async Task Does_not_enumerate_processes_without_a_web_block()
    {
        _processes.Running.Add(new ProcessInfo(1, "chrome.exe", null));

        Assert.Empty(await SweepAfter(TimeSpan.FromMinutes(1), AppOnlyBlock));
        Assert.Equal(0, _processes.ListCalls);
    }

    [Fact]
    public async Task Failed_kill_is_not_reported()
    {
        _processes.Running.Add(new ProcessInfo(1, "chrome.exe", null));
        _processes.FailKills = true;

        Assert.Empty(await SweepAfter(TimeSpan.FromSeconds(7), WebBlock));
        Assert.Empty(await new LogRepository(Db).GetRecentAsync(10));
    }

    [Fact]
    public async Task Pid_reused_by_a_non_browser_before_the_kill_is_left_alone()
    {
        _processes.Running.Add(new ProcessInfo(1, "chrome.exe", null));
        _processes.IdentityAtKill[1] = new ProcessInfo(1, "code.exe", @"c:\tools\code.exe");

        Assert.Empty(await SweepAfter(TimeSpan.FromSeconds(7), WebBlock));
        Assert.Empty(_processes.Killed);
    }
}
