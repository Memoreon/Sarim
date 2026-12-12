using FocusGuard.Core.Desktop;

namespace FocusGuard.Core.Tests.Desktop;

public class WindowPlacementTests
{
    private static readonly ScreenRect Primary = new(0, 0, 1920, 1040);
    private static readonly ScreenRect RightMonitor = new(1920, 0, 2560, 1400);
    private const double MinWidth = 940, MinHeight = 640;

    private static WindowPlacement? Fit(WindowPlacement saved, params ScreenRect[] screens) =>
        WindowPlacementMath.Fit(saved, screens, MinWidth, MinHeight);

    [Fact]
    public void Fully_visible_placement_is_kept()
    {
        var saved = new WindowPlacement(100, 80, 1180, 800, false);
        Assert.Equal(saved, Fit(saved, Primary));
    }

    [Fact]
    public void Maximized_flag_is_preserved()
    {
        var saved = new WindowPlacement(100, 80, 1180, 800, true);
        Assert.True(Fit(saved, Primary)!.Maximized);
    }

    [Fact]
    public void Window_on_a_secondary_monitor_stays_there()
    {
        var saved = new WindowPlacement(2200, 100, 1200, 900, false);
        Assert.Equal(saved, Fit(saved, Primary, RightMonitor));
    }

    [Fact]
    public void Window_on_a_monitor_that_was_unplugged_moves_onto_a_remaining_screen()
    {
        var saved = new WindowPlacement(2200, 100, 1200, 900, false);
        var fitted = Fit(saved, Primary)!;
        Assert.InRange(fitted.Left, Primary.Left, Primary.Right - fitted.Width);
        Assert.InRange(fitted.Top, Primary.Top, Primary.Bottom - fitted.Height);
        Assert.Equal(1200, fitted.Width);
        Assert.Equal(900, fitted.Height);
    }

    [Fact]
    public void Window_hanging_off_an_edge_is_pulled_back_inside()
    {
        var fitted = Fit(new WindowPlacement(1500, 600, 1180, 800, false), Primary)!;
        Assert.Equal(1920 - 1180, fitted.Left);
        Assert.Equal(1040 - 800, fitted.Top);
    }

    [Fact]
    public void Window_above_the_top_edge_is_moved_down_so_the_title_bar_is_reachable()
    {
        var fitted = Fit(new WindowPlacement(100, -300, 1180, 800, false), Primary)!;
        Assert.Equal(0, fitted.Top);
    }

    [Fact]
    public void Oversized_window_shrinks_to_the_screen()
    {
        var fitted = Fit(new WindowPlacement(0, 0, 4000, 3000, false), Primary)!;
        Assert.Equal(1920, fitted.Width);
        Assert.Equal(1040, fitted.Height);
    }

    [Fact]
    public void Undersized_window_grows_to_the_minimum()
    {
        var fitted = Fit(new WindowPlacement(100, 100, 200, 100, false), Primary)!;
        Assert.Equal(MinWidth, fitted.Width);
        Assert.Equal(MinHeight, fitted.Height);
    }

    [Theory]
    [InlineData(double.NaN, 0, 1180, 800)]
    [InlineData(0, double.PositiveInfinity, 1180, 800)]
    [InlineData(0, 0, 0, 800)]
    [InlineData(0, 0, 1180, -5)]
    public void Corrupt_values_are_rejected(double left, double top, double width, double height) =>
        Assert.Null(Fit(new WindowPlacement(left, top, width, height, false), Primary));

    [Fact]
    public void No_screens_means_no_placement() =>
        Assert.Null(Fit(new WindowPlacement(0, 0, 1180, 800, false)));

    [Fact]
    public void Picks_the_screen_with_the_largest_overlap()
    {
        // Mostly on the right monitor, a sliver on the primary: it belongs to the right monitor.
        var fitted = Fit(new WindowPlacement(1800, 100, 1200, 900, false), Primary, RightMonitor)!;
        Assert.Equal(1920, fitted.Left);
    }
}
