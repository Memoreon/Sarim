using FocusGuard.Core.Models;
using FocusGuard.Core.Scheduling;
using static System.DayOfWeek;

namespace FocusGuard.Core.Tests.Scheduling;

public class ScheduleEngineTests
{
    private static DateTime At(DayOfWeek day, int hour, int minute = 0)
    {
        var anchor = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Local);
        var offset = ((int)day - (int)anchor.DayOfWeek + 7) % 7;
        return anchor.AddDays(offset).AddHours(hour).AddMinutes(minute);
    }

    private static TimeWindow W(DayOfWeek day, int sh, int sm, int eh, int em) =>
        new(day, new TimeOnly(sh, sm), new TimeOnly(eh, em));

    [Fact]
    public void TimeWindow_rejects_zero_length()
    {
        Assert.Throws<ArgumentException>(() => W(Monday, 9, 0, 9, 0));
    }

    [Fact]
    public void Window_ending_before_it_starts_wraps_past_midnight()
    {
        var w = W(Monday, 22, 0, 2, 0);

        Assert.True(w.WrapsMidnight);
        Assert.Equal(TimeSpan.FromHours(4), w.Duration);
    }

    [Theory]
    [InlineData(Monday, 9, 0, true)]     // start is inclusive
    [InlineData(Monday, 16, 59, true)]
    [InlineData(Monday, 17, 0, false)]   // end is exclusive
    [InlineData(Monday, 8, 59, false)]
    [InlineData(Tuesday, 10, 0, false)]  // wrong day
    public void IsActive_respects_day_and_bounds(DayOfWeek day, int hour, int minute, bool expected)
    {
        var windows = new[] { W(Monday, 9, 0, 17, 0) };

        Assert.Equal(expected, ScheduleEngine.IsActive(windows, At(day, hour, minute)));
    }

    [Theory]
    [InlineData(Monday, 21, 59, false)]
    [InlineData(Monday, 23, 0, true)]
    [InlineData(Tuesday, 1, 30, true)]
    [InlineData(Tuesday, 2, 0, false)]
    public void Window_crossing_midnight_stays_active_into_next_day(DayOfWeek day, int hour, int minute, bool expected)
    {
        var windows = new[] { W(Monday, 22, 0, 2, 0) };

        Assert.Equal(expected, ScheduleEngine.IsActive(windows, At(day, hour, minute)));
    }

    [Fact]
    public void Saturday_night_window_wraps_into_Sunday_across_week_boundary()
    {
        var windows = new[] { W(Saturday, 23, 0, 1, 0) };

        Assert.True(ScheduleEngine.IsActive(windows, At(Sunday, 0, 30)));
        Assert.False(ScheduleEngine.IsActive(windows, At(Sunday, 1, 0)));
    }

    [Fact]
    public void Disabled_schedule_is_never_active()
    {
        var schedule = new Schedule { Name = "Work", Enabled = false, Windows = [W(Monday, 9, 0, 17, 0)] };

        Assert.False(ScheduleEngine.IsScheduleActive(schedule, At(Monday, 10)));
    }

    [Fact]
    public void Enabled_schedule_is_active_inside_window()
    {
        var schedule = new Schedule { Name = "Work", Windows = [W(Monday, 9, 0, 17, 0)] };

        Assert.True(ScheduleEngine.IsScheduleActive(schedule, At(Monday, 10)));
    }

    [Fact]
    public void Overlapping_windows_on_same_day_overlap()
    {
        Assert.True(ScheduleEngine.Overlaps(W(Monday, 9, 0, 12, 0), W(Monday, 11, 0, 14, 0)));
    }

    [Fact]
    public void Adjacent_windows_do_not_overlap()
    {
        Assert.False(ScheduleEngine.Overlaps(W(Monday, 9, 0, 12, 0), W(Monday, 12, 0, 15, 0)));
    }

    [Fact]
    public void Same_times_on_different_days_do_not_overlap()
    {
        Assert.False(ScheduleEngine.Overlaps(W(Monday, 9, 0, 12, 0), W(Tuesday, 9, 0, 12, 0)));
    }

    [Fact]
    public void Midnight_wrapping_window_overlaps_next_morning()
    {
        Assert.True(ScheduleEngine.Overlaps(W(Monday, 22, 0, 2, 0), W(Tuesday, 1, 0, 3, 0)));
    }

    [Fact]
    public void Week_wrapping_window_overlaps_sunday_morning()
    {
        Assert.True(ScheduleEngine.Overlaps(W(Saturday, 23, 0, 1, 0), W(Sunday, 0, 30, 2, 0)));
    }

    [Fact]
    public void HasOverlaps_detects_any_conflicting_pair()
    {
        var clean = new[] { W(Monday, 9, 0, 12, 0), W(Monday, 13, 0, 15, 0) };
        var conflicting = new[] { W(Monday, 9, 0, 12, 0), W(Wednesday, 1, 0, 2, 0), W(Monday, 11, 0, 13, 0) };

        Assert.False(ScheduleEngine.HasOverlaps(clean));
        Assert.True(ScheduleEngine.HasOverlaps(conflicting));
    }

    [Fact]
    public void GetActiveBlockEnd_is_null_when_not_active()
    {
        Assert.Null(ScheduleEngine.GetActiveBlockEnd([W(Monday, 9, 0, 12, 0)], At(Monday, 13)));
    }

    [Fact]
    public void GetActiveBlockEnd_merges_adjacent_windows()
    {
        var windows = new[] { W(Monday, 9, 0, 12, 0), W(Monday, 12, 0, 15, 0) };

        Assert.Equal(At(Monday, 15), ScheduleEngine.GetActiveBlockEnd(windows, At(Monday, 10)));
    }

    [Fact]
    public void GetActiveBlockEnd_follows_window_past_midnight()
    {
        Assert.Equal(At(Tuesday, 2), ScheduleEngine.GetActiveBlockEnd([W(Monday, 22, 0, 2, 0)], At(Monday, 23)));
    }

    [Fact]
    public void GetActiveBlockEnd_returns_MaxValue_when_schedule_covers_whole_week()
    {
        var windows = Enum.GetValues<DayOfWeek>()
            .SelectMany(d => new[] { W(d, 0, 0, 23, 59), W(d, 23, 59, 0, 0) })
            .ToArray();

        Assert.Equal(DateTime.MaxValue, ScheduleEngine.GetActiveBlockEnd(windows, At(Thursday, 8)));
    }
}
