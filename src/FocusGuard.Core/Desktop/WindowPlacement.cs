namespace FocusGuard.Core.Desktop;

/// <summary>A screen's work area in device-independent units.</summary>
public readonly record struct ScreenRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

/// <summary>A window's restored bounds (device-independent units) and whether it was maximized.</summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);

/// <summary>Fits a remembered window placement onto the screens that exist now.</summary>
public static class WindowPlacementMath
{
    /// <summary>
    /// Returns the placement moved and sized so it lies fully inside the work area it overlaps most (or the
    /// first screen when it overlaps none, e.g. its monitor was unplugged), never smaller than the minimum
    /// size nor larger than that screen. Returns null for corrupt values or when there are no screens.
    /// </summary>
    public static WindowPlacement? Fit(WindowPlacement saved, IReadOnlyList<ScreenRect> screens, double minWidth, double minHeight)
    {
        if (screens.Count == 0) return null;
        if (!IsFinite(saved.Left) || !IsFinite(saved.Top) || !(saved.Width > 0) || !(saved.Height > 0)
            || !IsFinite(saved.Width) || !IsFinite(saved.Height))
            return null;

        var screen = screens[0];
        var best = 0.0;
        foreach (var candidate in screens)
        {
            var overlap = Overlap(saved, candidate);
            if (overlap > best)
            {
                best = overlap;
                screen = candidate;
            }
        }

        var width = Math.Min(Math.Max(saved.Width, minWidth), screen.Width);
        var height = Math.Min(Math.Max(saved.Height, minHeight), screen.Height);
        var left = Math.Clamp(saved.Left, screen.Left, screen.Right - width);
        var top = Math.Clamp(saved.Top, screen.Top, screen.Bottom - height);
        return new WindowPlacement(left, top, width, height, saved.Maximized);
    }

    private static double Overlap(WindowPlacement w, ScreenRect s)
    {
        var x = Math.Min(w.Left + w.Width, s.Right) - Math.Max(w.Left, s.Left);
        var y = Math.Min(w.Top + w.Height, s.Bottom) - Math.Max(w.Top, s.Top);
        return x > 0 && y > 0 ? x * y : 0;
    }

    private static bool IsFinite(double value) => double.IsFinite(value);
}
