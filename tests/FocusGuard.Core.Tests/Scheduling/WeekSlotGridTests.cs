using FocusGuard.Core.Models;
using FocusGuard.Core.Scheduling;

namespace FocusGuard.Core.Tests.Scheduling;

public class WeekSlotGridTests
{
    private static TimeOnly T(int h, int m = 0) => new(h, m);

    [Fact]
    public void Grid_has_seven_days_of_half_hour_slots()
    {
        var grid = new WeekSlotGrid();

        Assert.Equal(48, WeekSlotGrid.SlotsPerDay);
        Assert.False(grid[DayOfWeek.Monday, 0]);
    }

    [Fact]
    public void Window_marks_its_slots()
    {
        var grid = WeekSlotGrid.FromWindows([new TimeWindow(DayOfWeek.Monday, T(9), T(10, 30))]);

        Assert.False(grid[DayOfWeek.Monday, 17]);
        Assert.True(grid[DayOfWeek.Monday, 18]);
        Assert.True(grid[DayOfWeek.Monday, 20]);
        Assert.False(grid[DayOfWeek.Monday, 21]);
    }

    [Fact]
    public void Off_grid_times_round_outward()
    {
        var grid = WeekSlotGrid.FromWindows([new TimeWindow(DayOfWeek.Tuesday, T(9, 15), T(9, 45))]);

        Assert.True(grid[DayOfWeek.Tuesday, 18]);
        Assert.True(grid[DayOfWeek.Tuesday, 19]);
        Assert.False(grid[DayOfWeek.Tuesday, 20]);
    }

    [Fact]
    public void Window_wrapping_midnight_continues_on_next_day_and_saturday_wraps_to_sunday()
    {
        var grid = WeekSlotGrid.FromWindows([new TimeWindow(DayOfWeek.Saturday, T(23), T(1))]);

        Assert.True(grid[DayOfWeek.Saturday, 46]);
        Assert.True(grid[DayOfWeek.Saturday, 47]);
        Assert.True(grid[DayOfWeek.Sunday, 0]);
        Assert.True(grid[DayOfWeek.Sunday, 1]);
        Assert.False(grid[DayOfWeek.Sunday, 2]);
    }

    [Fact]
    public void Contiguous_slots_become_one_window()
    {
        var grid = new WeekSlotGrid();
        for (var s = 18; s < 24; s++) grid[DayOfWeek.Wednesday, s] = true;

        var window = Assert.Single(grid.ToWindows());

        Assert.Equal(new TimeWindow(DayOfWeek.Wednesday, T(9), T(12)), window);
    }

    [Fact]
    public void Run_reaching_end_of_day_ends_at_midnight()
    {
        var grid = new WeekSlotGrid();
        grid[DayOfWeek.Friday, 46] = true;
        grid[DayOfWeek.Friday, 47] = true;

        var window = Assert.Single(grid.ToWindows());

        Assert.Equal(T(23), window.Start);
        Assert.Equal(T(0), window.End);
        Assert.Equal(TimeSpan.FromHours(1), window.Duration);
    }

    [Fact]
    public void Whole_day_is_split_into_two_valid_windows()
    {
        var grid = new WeekSlotGrid();
        for (var s = 0; s < 48; s++) grid[DayOfWeek.Sunday, s] = true;

        var windows = grid.ToWindows();

        Assert.Equal(2, windows.Count);
        Assert.Equal(TimeSpan.FromHours(24), TimeSpan.FromTicks(windows.Sum(w => w.Duration.Ticks)));
    }

    [Fact]
    public void Round_trip_preserves_painted_slots()
    {
        var grid = new WeekSlotGrid();
        grid[DayOfWeek.Monday, 0] = true;
        grid[DayOfWeek.Monday, 1] = true;
        grid[DayOfWeek.Monday, 30] = true;
        for (var s = 0; s < 48; s++) grid[DayOfWeek.Thursday, s] = true;
        grid[DayOfWeek.Saturday, 47] = true;

        var copy = WeekSlotGrid.FromWindows(grid.ToWindows());

        Assert.Equal(grid, copy);
    }

    [Fact]
    public void Fill_range_sets_a_rectangle()
    {
        var grid = new WeekSlotGrid();

        grid.Fill(DayOfWeek.Monday, DayOfWeek.Friday, 18, 33, true);

        Assert.Equal(5, grid.ToWindows().Count);
        Assert.True(grid[DayOfWeek.Friday, 33]);
        Assert.False(grid[DayOfWeek.Saturday, 18]);
    }

    [Fact]
    public void Clone_is_equal_but_independent()
    {
        var grid = new WeekSlotGrid();
        grid[DayOfWeek.Monday, 3] = true;

        var copy = grid.Clone();
        copy[DayOfWeek.Monday, 4] = true;

        Assert.True(grid[DayOfWeek.Monday, 3] && copy[DayOfWeek.Monday, 3]);
        Assert.False(grid[DayOfWeek.Monday, 4]);
    }
}
