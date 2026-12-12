using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Tests.TestDoubles;

namespace FocusGuard.Core.Tests.Enforcement;

public class HeartbeatTrackerTests
{
    private readonly FakeClock _clock = new();
    private HeartbeatTracker NewTracker() => new(_clock);

    [Fact]
    public void Browser_that_never_reported_is_not_alive()
    {
        Assert.False(NewTracker().IsAlive("chrome"));
    }

    [Fact]
    public void Heartbeat_is_valid_for_six_seconds()
    {
        var tracker = NewTracker();
        tracker.Record("chrome");

        _clock.Advance(TimeSpan.FromMilliseconds(5999));
        Assert.True(tracker.IsAlive("chrome"));

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(tracker.IsAlive("chrome"));
    }

    [Fact]
    public void Expiry_uses_uptime_so_setting_clock_back_does_not_keep_heartbeat_alive()
    {
        var tracker = NewTracker();
        tracker.Record("msedge");

        _clock.AdvanceUptimeOnly(TimeSpan.FromSeconds(10));

        Assert.False(tracker.IsAlive("msedge"));
    }

    [Fact]
    public void Browser_names_are_case_insensitive()
    {
        var tracker = NewTracker();
        tracker.Record("Brave");

        Assert.True(tracker.IsAlive("brave"));
    }

    [Fact]
    public void Heartbeat_from_previous_boot_is_not_alive()
    {
        var tracker = NewTracker();
        tracker.Record("chrome");

        _clock.Reboot(TimeSpan.FromSeconds(1), uptimeAfterBootMs: _clock.UptimeMs + 1000);

        Assert.False(tracker.IsAlive("chrome"));
    }

    [Fact]
    public void LastSeen_reports_wall_clock_time_of_heartbeat()
    {
        var tracker = NewTracker();
        var at = _clock.UtcNow;
        tracker.Record("chrome");

        Assert.Equal(at, tracker.LastSeenUtc("chrome"));
        Assert.Null(tracker.LastSeenUtc("brave"));
    }
}
