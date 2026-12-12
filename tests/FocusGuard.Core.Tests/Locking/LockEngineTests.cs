using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Tests.TestDoubles;

namespace FocusGuard.Core.Tests.Locking;

public class LockEngineTests
{
    private static readonly Func<long, Schedule?> NoSchedules = _ => null;

    private static LockEvaluation Eval(LockRecord lck, FakeClock clock, Func<long, Schedule?>? schedules = null) =>
        LockEngine.Evaluate(lck, clock, schedules ?? NoSchedules, TimeZoneInfo.Utc);

    [Fact]
    public void Timer_lock_enforces_until_duration_passes()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(30), blockListId: 1, clock);

        clock.Advance(TimeSpan.FromMinutes(29));
        var during = Eval(lck, clock);
        clock.Advance(TimeSpan.FromMinutes(1));
        var after = Eval(during.Lock, clock);

        Assert.True(during.IsEnforcing);
        Assert.Equal(TimeSpan.FromMinutes(1), during.Remaining);
        Assert.False(after.IsEnforcing);
        Assert.Equal(LockStatus.Expired, after.Lock.Status);
        Assert.Equal(clock.UtcNow, after.Lock.EndedUtc);
    }

    [Fact]
    public void Timer_lock_survives_system_clock_jump()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(30), blockListId: 1, clock);

        clock.SetWallClock(clock.UtcNow.AddDays(1));
        var result = Eval(lck, clock);

        Assert.True(result.IsEnforcing);
        Assert.Equal(LockStatus.Active, result.Lock.Status);
    }

    [Fact]
    public void Expired_lock_stays_expired()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(1), blockListId: 1, clock);
        clock.Advance(TimeSpan.FromMinutes(2));
        var expired = Eval(lck, clock).Lock;

        clock.Reboot(TimeSpan.FromHours(-10));
        var again = Eval(expired, clock);

        Assert.Equal(LockStatus.Expired, again.Lock.Status);
        Assert.False(again.IsEnforcing);
    }

    [Fact]
    public void Evaluate_preserves_lock_identity()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(5), blockListId: 7, clock) with { Id = 42 };

        var result = Eval(lck, clock);

        Assert.Equal(42, result.Lock.Id);
        Assert.Equal(7, result.Lock.BlockListId);
    }

    [Fact]
    public void Restart_lock_enforces_until_reboot()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRestart(blockListId: 1, clock);

        clock.Advance(TimeSpan.FromDays(3));
        var beforeReboot = Eval(lck, clock);
        clock.Reboot(TimeSpan.FromMinutes(1));
        var afterReboot = Eval(beforeReboot.Lock, clock);

        Assert.True(beforeReboot.IsEnforcing);
        Assert.Null(beforeReboot.Remaining);
        Assert.False(afterReboot.IsEnforcing);
        Assert.Equal(LockStatus.Expired, afterReboot.Lock.Status);
    }

    [Theory]
    [InlineData(39)]
    [InlineData(81)]
    public void Random_text_lock_rejects_lengths_outside_40_to_80(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LockEngine.CreateRandomText(1, length, duration: null, new FakeClock()));
    }

    [Fact]
    public void Random_text_lock_without_duration_enforces_indefinitely()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRandomText(1, 50, duration: null, clock);

        clock.Advance(TimeSpan.FromDays(30));

        Assert.True(Eval(lck, clock).IsEnforcing);
    }

    [Fact]
    public void Random_text_lock_with_duration_expires_on_its_own()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRandomText(1, 50, TimeSpan.FromMinutes(10), clock);

        clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(LockStatus.Expired, Eval(lck, clock).Lock.Status);
    }

    [Fact]
    public void Correct_random_text_unlocks_early()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRandomText(1, 50, duration: null, clock);
        var challenge = RandomTextChallenge.Generate(50);

        var ok = LockEngine.TryUnlockWithText(lck, challenge, challenge, clock, out var unlocked);

        Assert.True(ok);
        Assert.Equal(LockStatus.UnlockedEarly, unlocked.Status);
        Assert.Equal(clock.UtcNow, unlocked.EndedUtc);
        Assert.False(Eval(unlocked, clock).IsEnforcing);
    }

    [Fact]
    public void Wrong_random_text_does_not_unlock()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRandomText(1, 50, duration: null, clock);
        var challenge = RandomTextChallenge.Generate(50);

        var ok = LockEngine.TryUnlockWithText(lck, challenge, challenge[..^1] + "#", clock, out var result);

        Assert.False(ok);
        Assert.Equal(LockStatus.Active, result.Status);
    }

    [Fact]
    public void Challenge_shorter_than_lock_requires_is_rejected()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateRandomText(1, 60, duration: null, clock);
        var shortChallenge = RandomTextChallenge.Generate(40);

        Assert.False(LockEngine.TryUnlockWithText(lck, shortChallenge, shortChallenge, clock, out _));
    }

    [Fact]
    public void Timer_lock_cannot_be_unlocked_with_text()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(30), 1, clock);
        var challenge = RandomTextChallenge.Generate(50);

        Assert.False(LockEngine.TryUnlockWithText(lck, challenge, challenge, clock, out _));
    }

    [Fact]
    public void Schedule_lock_enforces_only_inside_schedule_window()
    {
        var clock = new FakeClock(); // Monday 10:00 UTC
        var schedule = new Schedule
        {
            Id = 5, Name = "Work", BlockListId = 1,
            Windows = [new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(12, 0))],
        };
        var lck = LockEngine.CreateSchedule(scheduleId: 5, blockListId: 1, clock);

        var inside = Eval(lck, clock, id => id == 5 ? schedule : null);
        clock.Advance(TimeSpan.FromHours(3));
        var outside = Eval(inside.Lock, clock, id => id == 5 ? schedule : null);

        Assert.True(inside.IsEnforcing);
        Assert.Equal(TimeSpan.FromHours(2), inside.Remaining);
        Assert.False(outside.IsEnforcing);
        Assert.Equal(LockStatus.Active, outside.Lock.Status);
    }

    [Fact]
    public void Schedule_lock_expires_when_schedule_no_longer_exists()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateSchedule(scheduleId: 5, blockListId: 1, clock);

        Assert.Equal(LockStatus.Expired, Eval(lck, clock).Lock.Status);
    }

    [Fact]
    public void Frozen_turkey_locks_whole_pc_for_duration()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateFrozenTurkey(TimeSpan.FromMinutes(20), clock);

        var during = Eval(lck, clock);
        clock.Advance(TimeSpan.FromMinutes(20));
        var after = Eval(during.Lock, clock);

        Assert.Equal(LockType.FrozenTurkey, lck.Type);
        Assert.Null(lck.BlockListId);
        Assert.True(during.IsEnforcing);
        Assert.False(after.IsEnforcing);
    }

    [Fact]
    public void Enforcing_lock_makes_only_its_blocklist_read_only()
    {
        var clock = new FakeClock();
        var eval = Eval(LockEngine.CreateTimer(TimeSpan.FromMinutes(30), blockListId: 1, clock), clock);

        Assert.False(LockEngine.IsBlockListEditable(1, [eval]));
        Assert.True(LockEngine.IsBlockListEditable(2, [eval]));
    }

    [Fact]
    public void Global_lock_makes_every_blocklist_read_only()
    {
        var clock = new FakeClock();
        var eval = Eval(LockEngine.CreateTimer(TimeSpan.FromMinutes(30), blockListId: null, clock), clock);

        Assert.False(LockEngine.IsBlockListEditable(99, [eval]));
    }

    [Fact]
    public void Expired_lock_does_not_block_edits()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(1), blockListId: 1, clock);
        clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True(LockEngine.IsBlockListEditable(1, [Eval(lck, clock)]));
    }
}
