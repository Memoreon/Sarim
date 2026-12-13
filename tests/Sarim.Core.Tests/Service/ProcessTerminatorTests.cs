using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Models;
using Sarim.Core.Tests.Data;
using Sarim.Core.Tests.TestDoubles;
using Sarim.Service.Enforcement;
using Sarim.Service.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace Sarim.Core.Tests.Service;

public class ProcessTerminatorTests : DatabaseTestBase
{
    private readonly FakeProcessController _processes = new();
    private readonly FakeGuard _guard = new();

    private static readonly ActiveRuleSet SteamBlocked = ActiveRuleSet.Empty with { ExecutableNames = ["steam.exe"] };

    private ProcessTerminator NewTerminator() =>
        new(_processes, _guard, new LogRepository(Db), new FakeClock(), NullLogger<ProcessTerminator>.Instance);

    [Fact]
    public async Task Kills_blocked_processes_and_logs_them()
    {
        _processes.Running.AddRange([new ProcessInfo(10, "steam.exe", null), new ProcessInfo(11, "notepad.exe", null)]);

        var killed = await NewTerminator().SweepAsync(SteamBlocked, CancellationToken.None);

        Assert.Equal(10, Assert.Single(killed).Id);
        Assert.Equal(new[] { 10 }, _processes.Killed);
        var log = Assert.Single(await new LogRepository(Db).GetRecentAsync(10));
        Assert.Equal(LogKind.Block, log.Kind);
        Assert.Contains("steam.exe", log.Detail);
    }

    [Fact]
    public async Task Does_nothing_when_enforcement_is_bypassed()
    {
        _guard.Basic = false;
        _processes.Running.Add(new ProcessInfo(10, "steam.exe", null));

        Assert.Empty(await NewTerminator().SweepAsync(SteamBlocked, CancellationToken.None));
        Assert.Empty(_processes.Killed);
    }

    [Fact]
    public async Task Never_kills_its_own_process()
    {
        _processes.Running.Add(new ProcessInfo(Environment.ProcessId, "steam.exe", null));

        Assert.Empty(await NewTerminator().SweepAsync(SteamBlocked, CancellationToken.None));
    }

    [Fact]
    public async Task Skips_process_enumeration_when_no_app_rules_are_active()
    {
        await NewTerminator().SweepAsync(ActiveRuleSet.Empty, CancellationToken.None);

        Assert.Equal(0, _processes.ListCalls);
    }

    [Fact]
    public async Task Failed_kill_is_not_reported_or_logged()
    {
        _processes.Running.Add(new ProcessInfo(10, "steam.exe", null));
        _processes.FailKills = true;

        Assert.Empty(await NewTerminator().SweepAsync(SteamBlocked, CancellationToken.None));
        Assert.Empty(await new LogRepository(Db).GetRecentAsync(10));
    }

    [Fact]
    public async Task Pid_reused_by_an_unblocked_process_before_the_kill_is_left_alone()
    {
        _processes.Running.Add(new ProcessInfo(10, "steam.exe", null));
        _processes.IdentityAtKill[10] = new ProcessInfo(10, "notepad.exe", @"c:\windows\notepad.exe");

        Assert.Empty(await NewTerminator().SweepAsync(SteamBlocked, CancellationToken.None));
        Assert.Empty(_processes.Killed);
        Assert.Empty(await new LogRepository(Db).GetRecentAsync(10));
    }
}
