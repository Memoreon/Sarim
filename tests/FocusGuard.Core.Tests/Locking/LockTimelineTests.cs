using FocusGuard.Core.Tests.TestDoubles;
using FocusGuard.Core.Time;

namespace FocusGuard.Core.Tests.Locking;

public class LockTimelineTests
{
    private static readonly TimeSpan ThirtyMinutes = TimeSpan.FromMinutes(30);

    [Fact]
    public void New_timeline_has_nothing_elapsed()
    {
        var timeline = LockTimeline.Start(ThirtyMinutes, new FakeClock());

        Assert.Equal(TimeSpan.Zero, timeline.Elapsed);
        Assert.Equal(ThirtyMinutes, timeline.Remaining);
        Assert.False(timeline.IsComplete);
    }

    [Fact]
    public void Start_rejects_non_positive_duration()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LockTimeline.Start(TimeSpan.Zero, new FakeClock()));
    }

    [Fact]
    public void Real_time_passing_counts_toward_the_lock()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.Advance(TimeSpan.FromMinutes(10));
        timeline = timeline.Advance(clock);

        Assert.Equal(TimeSpan.FromMinutes(10), timeline.Elapsed);
    }

    [Fact]
    public void Moving_system_clock_forward_does_not_shorten_the_lock()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.Advance(TimeSpan.FromMinutes(1));
        clock.SetWallClock(clock.UtcNow.AddHours(2)); // tamper
        timeline = timeline.Advance(clock);

        Assert.False(timeline.IsComplete);
        Assert.Equal(TimeSpan.FromMinutes(29), timeline.Remaining);
    }

    [Fact]
    public void Moving_system_clock_backward_does_not_extend_the_lock()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.SetWallClock(clock.UtcNow.AddHours(-5));
        clock.AdvanceUptimeOnly(TimeSpan.FromMinutes(31));
        timeline = timeline.Advance(clock);

        Assert.True(timeline.IsComplete);
        Assert.Equal(TimeSpan.Zero, timeline.Remaining);
    }

    [Fact]
    public void Repeated_advances_accumulate_without_double_counting()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.Advance(TimeSpan.FromMinutes(5));
        timeline = timeline.Advance(clock);
        timeline = timeline.Advance(clock); // no time passed
        clock.Advance(TimeSpan.FromMinutes(5));
        timeline = timeline.Advance(clock);

        Assert.Equal(TimeSpan.FromMinutes(10), timeline.Elapsed);
    }

    [Fact]
    public void Time_powered_off_counts_using_wall_clock_after_reboot()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.Advance(TimeSpan.FromMinutes(5));
        timeline = timeline.Advance(clock);
        clock.Reboot(wallClockDelta: TimeSpan.FromMinutes(10));
        timeline = timeline.Advance(clock);

        Assert.Equal(TimeSpan.FromMinutes(15), timeline.Elapsed);
        Assert.Equal(clock.BootId, timeline.CheckpointBootId);
    }

    [Fact]
    public void Reboot_with_clock_set_backward_adds_no_time()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.Reboot(wallClockDelta: TimeSpan.FromHours(-3));
        timeline = timeline.Advance(clock);

        Assert.Equal(TimeSpan.Zero, timeline.Elapsed);
    }

    [Fact]
    public void Same_boot_after_reboot_uses_uptime_again()
    {
        var clock = new FakeClock();
        var timeline = LockTimeline.Start(ThirtyMinutes, clock);

        clock.Reboot(wallClockDelta: TimeSpan.FromMinutes(2));
        timeline = timeline.Advance(clock);
        clock.Advance(TimeSpan.FromMinutes(3));
        clock.SetWallClock(clock.UtcNow.AddDays(1)); // tamper after reboot
        timeline = timeline.Advance(clock);

        Assert.Equal(TimeSpan.FromMinutes(5), timeline.Elapsed);
    }
}
