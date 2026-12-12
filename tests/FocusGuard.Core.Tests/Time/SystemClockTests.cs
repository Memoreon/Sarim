using FocusGuard.Core.Time;

namespace FocusGuard.Core.Tests.Time;

public class SystemClockTests
{
    [Fact]
    public void Uptime_comes_from_monotonic_tick_count()
    {
        var clock = new SystemClock();

        var before = Environment.TickCount64;
        var uptime = clock.UptimeMs;
        var after = Environment.TickCount64;

        Assert.InRange(uptime, before, after);
    }

    [Fact]
    public void BootId_is_stable_within_a_boot_session()
    {
        var a = new SystemClock().BootId;
        var b = new SystemClock().BootId;

        Assert.False(string.IsNullOrWhiteSpace(a));
        Assert.Equal(a, b);
    }
}
