using FocusGuard.Core.Time;

namespace FocusGuard.Core.Tests.Time;

public class DurationTextTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59.4, "0:59")]
    [InlineData(59.6, "1:00")]
    [InlineData(1500, "25:00")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3 * 3600 + 5 * 60 + 9, "3:05:09")]
    [InlineData(2 * 86400 + 3600, "2d 01:00:00")]
    public void Clock_format(double seconds, string expected) =>
        Assert.Equal(expected, DurationText.Clock(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Negative_durations_clamp_to_zero() =>
        Assert.Equal("0:00", DurationText.Clock(TimeSpan.FromSeconds(-5)));

    [Theory]
    [InlineData(30, "30 seconds")]
    [InlineData(60, "1 minute")]
    [InlineData(25 * 60, "25 minutes")]
    [InlineData(3600, "1 hour")]
    [InlineData(90 * 60, "1 hour 30 minutes")]
    [InlineData(86400 * 3, "3 days")]
    [InlineData(86400 + 7200, "1 day 2 hours")]
    public void Words_format(double seconds, string expected) =>
        Assert.Equal(expected, DurationText.Words(TimeSpan.FromSeconds(seconds)));
}
