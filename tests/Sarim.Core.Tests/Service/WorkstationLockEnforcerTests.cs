using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Models;
using Sarim.Core.Tests.Data;
using Sarim.Core.Tests.TestDoubles;
using Sarim.Service.Enforcement;
using Microsoft.Extensions.Logging.Abstractions;

namespace Sarim.Core.Tests.Service;

/// <summary>SEC-014: the session 0 service enforces a Workstation Lock itself via WTSDisconnectSession.</summary>
public sealed class WorkstationLockEnforcerTests : DatabaseTestBase
{
    private readonly FakeInteractiveSessionControl _sessions = new();
    private readonly FakeGuard _guard = new();

    private static readonly ActiveRuleSet WorkstationLocked = ActiveRuleSet.Empty with { WorkstationLockActive = true };

    private WorkstationLockEnforcer NewEnforcer() =>
        new(_sessions, _guard, new LogRepository(Db), new FakeClock(), NullLogger<WorkstationLockEnforcer>.Instance);

    [Fact]
    public async Task Disconnects_every_active_session_and_logs_it()
    {
        _sessions.ActiveSessions.AddRange([1, 3]);

        var disconnected = await NewEnforcer().SweepAsync(WorkstationLocked, CancellationToken.None);

        Assert.Equal([1, 3], disconnected);
        Assert.Equal([1, 3], _sessions.Disconnected);
        var log = Assert.Single(await new LogRepository(Db).GetRecentAsync(10));
        Assert.Equal(LogKind.Block, log.Kind);
        Assert.Equal("workstation", log.Category);
    }

    [Fact]
    public async Task Disconnects_again_when_the_user_reconnects()
    {
        var enforcer = NewEnforcer();
        _sessions.ActiveSessions.Add(1);
        await enforcer.SweepAsync(WorkstationLocked, CancellationToken.None);
        Assert.Empty(await enforcer.SweepAsync(WorkstationLocked, CancellationToken.None));

        _sessions.ActiveSessions.Add(1);
        await enforcer.SweepAsync(WorkstationLocked, CancellationToken.None);

        Assert.Equal([1, 1], _sessions.Disconnected);
    }

    [Fact]
    public async Task Never_touches_sessions_in_debug_or_dev_bypass_mode()
    {
        _guard.Strict = false;
        _sessions.ActiveSessions.Add(1);

        Assert.Empty(await NewEnforcer().SweepAsync(WorkstationLocked, CancellationToken.None));
        Assert.Empty(_sessions.Disconnected);
        Assert.Equal(0, _sessions.EnumerateCalls);
    }

    [Fact]
    public async Task Does_nothing_without_an_enforcing_workstation_lock()
    {
        _sessions.ActiveSessions.Add(1);
        var webAndApps = ActiveRuleSet.Empty with { Domains = ["reddit.com"], ExecutableNames = ["steam.exe"] };

        Assert.Empty(await NewEnforcer().SweepAsync(webAndApps, CancellationToken.None));
        Assert.Equal(0, _sessions.EnumerateCalls);
    }

    [Fact]
    public async Task Never_disconnects_session_zero()
    {
        _sessions.ActiveSessions.AddRange([0, 2]);

        Assert.Equal([2], await NewEnforcer().SweepAsync(WorkstationLocked, CancellationToken.None));
        Assert.DoesNotContain(0, _sessions.Disconnected);
    }

    [Fact]
    public async Task Failed_disconnect_is_not_reported_or_logged()
    {
        _sessions.ActiveSessions.Add(1);
        _sessions.FailDisconnect.Add(1);

        Assert.Empty(await NewEnforcer().SweepAsync(WorkstationLocked, CancellationToken.None));
        Assert.Empty(await new LogRepository(Db).GetRecentAsync(10));
    }
}
