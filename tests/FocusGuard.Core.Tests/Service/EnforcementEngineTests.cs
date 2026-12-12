using FocusGuard.Core.Data;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Tests.Data;
using FocusGuard.Core.Tests.TestDoubles;
using FocusGuard.Service.Enforcement;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusGuard.Core.Tests.Service;

public class EnforcementEngineTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new();

    private EnforcementEngine NewEngine() => new(
        new BlockListRepository(Db), new ScheduleRepository(Db), new LockRepository(Db), new LogRepository(Db),
        _clock, TimeZoneInfo.Utc, NullLogger<EnforcementEngine>.Instance);

    [Fact]
    public void Snapshot_is_empty_before_first_refresh()
    {
        var engine = NewEngine();

        Assert.False(engine.Current.Rules.WebBlockActive);
        Assert.Empty(engine.Current.Locks);
    }

    [Fact]
    public async Task Refresh_publishes_rules_of_enabled_lists()
    {
        var lists = new BlockListRepository(Db);
        var list = await lists.CreateAsync("Social");
        await lists.AddRuleAsync(list.Id, RuleType.Domain, "reddit.com");
        var engine = NewEngine();

        var snapshot = await engine.RefreshAsync(CancellationToken.None);

        Assert.Contains("reddit.com", snapshot.Rules.Domains);
        Assert.Same(snapshot, engine.Current);
    }

    [Fact]
    public async Task Locked_list_is_read_only_in_snapshot()
    {
        var list = await new BlockListRepository(Db).CreateAsync("Social");
        await new LockRepository(Db).AddAsync(LockEngine.CreateTimer(TimeSpan.FromMinutes(30), list.Id, _clock));

        var snapshot = await NewEngine().RefreshAsync(CancellationToken.None);

        Assert.True(snapshot.AnyLockEnforcing);
        Assert.False(snapshot.IsBlockListEditable(list.Id));
    }

    [Fact]
    public async Task Expired_lock_is_persisted_and_logged()
    {
        var locks = new LockRepository(Db);
        await locks.AddAsync(LockEngine.CreateTimer(TimeSpan.FromMinutes(1), null, _clock));
        _clock.Advance(TimeSpan.FromMinutes(2));

        var snapshot = await NewEngine().RefreshAsync(CancellationToken.None);

        Assert.Empty(snapshot.Locks);
        Assert.Empty(await locks.GetActiveAsync());
        Assert.Contains(await new LogRepository(Db).GetRecentAsync(10), e => e.Kind == LogKind.System);
    }

    [Fact]
    public async Task Timer_progress_is_persisted_so_it_survives_a_reboot()
    {
        var locks = new LockRepository(Db);
        await locks.AddAsync(LockEngine.CreateTimer(TimeSpan.FromMinutes(30), null, _clock));
        _clock.Advance(TimeSpan.FromMinutes(10));
        await NewEngine().RefreshAsync(CancellationToken.None);

        _clock.Reboot(wallClockDelta: TimeSpan.Zero);
        var afterReboot = await NewEngine().RefreshAsync(CancellationToken.None);

        var remaining = Assert.Single(afterReboot.Locks).Remaining;
        Assert.Equal(TimeSpan.FromMinutes(20), remaining);
    }
}
