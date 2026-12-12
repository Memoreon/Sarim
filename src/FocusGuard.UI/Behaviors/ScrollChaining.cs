using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// App-wide mouse-wheel behaviour, registered once at startup.
/// <para>
/// WPF's <see cref="ScrollViewer"/> marks every wheel event handled, even when it has nothing to scroll or is
/// already at its end, so a list or text box under the pointer stops the page around it from scrolling. Here a
/// scroll viewer that cannot move further in the wheel's direction hands the event to the next scroll viewer
/// up the tree instead (scroll chaining, as in Windows 11 apps and browsers).
/// </para>
/// <para>
/// Pixel-scrolling viewers also scroll by the wheel delta instead of a fixed three lines per event, so a
/// precision touchpad's two-finger gesture (many small deltas) scrolls smoothly rather than in jumps.
/// </para>
/// <para>
/// A closed combo box or a number box that does not have keyboard focus passes the wheel to the page, so
/// scrolling past one never changes its value by accident.
/// </para>
/// </summary>
public static class ScrollChaining
{
    private const double WheelDeltaPerNotch = 120.0;
    private const double PixelsPerLine = 16.0;
    private const long PendingValidityMs = 150;

    /// <summary>Offsets requested by recent wheel events that layout has not applied yet.</summary>
    private static readonly ConditionalWeakTable<ScrollViewer, PendingOffset> Pending = new();

    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;

        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(OnScrollViewerWheel));
        EventManager.RegisterClassHandler(typeof(ScrollViewer), ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
        EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnValueControlWheel));
        EventManager.RegisterClassHandler(typeof(Wpf.Ui.Controls.NumberBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnValueControlWheel));
    }

    /// <summary>
    /// Class handlers on <see cref="ScrollViewer"/> run before its own <c>OnMouseWheel</c>, so the event can be
    /// passed on before the viewer swallows it.
    /// </summary>
    private static void OnScrollViewerWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer viewer || e.Delta == 0) return;

        var current = CurrentOffset(viewer);
        var canMove = e.Delta > 0
            ? current > 0.5
            : current < viewer.ScrollableHeight - 0.5;

        if (!canMove)
        {
            // Nothing (more) to scroll here: let the next scroll viewer up the tree have it.
            if (FindParentScrollViewer(viewer) is null) return; // outermost: keep WPF's default behaviour
            e.Handled = true;
            Forward(viewer, e);
            return;
        }

        if (!viewer.CanContentScroll)
        {
            // Physical (pixel) scrolling: scroll in proportion to the delta for smooth touchpad gestures.
            var lines = SystemParameters.WheelScrollLines;
            var step = lines > 0 ? lines * PixelsPerLine : viewer.ViewportHeight;
            var target = Math.Clamp(current - e.Delta / WheelDeltaPerNotch * step, 0, viewer.ScrollableHeight);
            Pending.AddOrUpdate(viewer, new PendingOffset(target, Environment.TickCount64));
            viewer.ScrollToVerticalOffset(target);
            e.Handled = true;
        }
        // Item-based (virtualizing) lists keep WPF's own wheel handling while they can still move.
    }

    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is ScrollViewer viewer && Pending.TryGetValue(viewer, out var pending)
            && Math.Abs(viewer.VerticalOffset - pending.Target) < 0.5)
            Pending.Remove(viewer);
    }

    /// <summary>The offset the viewer is heading to: a recent wheel target that layout has not applied yet, else where it is.</summary>
    private static double CurrentOffset(ScrollViewer viewer)
    {
        if (Pending.TryGetValue(viewer, out var pending))
        {
            if (Environment.TickCount64 - pending.TickMs <= PendingValidityMs) return pending.Target;
            Pending.Remove(viewer);
        }
        return viewer.VerticalOffset;
    }

    private static void OnValueControlWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not Control control || control.IsKeyboardFocusWithin) return;
        if (control is ComboBox { IsDropDownOpen: true }) return;
        if (FindParentScrollViewer(control) is null) return;

        // The preview and bubbling wheel events share one Handled flag, so the control never sees this one.
        e.Handled = true;
        Forward(control, e);
    }

    private static void Forward(DependencyObject from, MouseWheelEventArgs e)
    {
        if (VisualTreeHelper.GetParent(from) is not UIElement parent) return;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = from,
        });
    }

    /// <summary>The nearest enclosing scroll viewer in the same visual tree (popups such as drop-downs have their own root, so none).</summary>
    private static ScrollViewer? FindParentScrollViewer(DependencyObject from)
    {
        for (var node = VisualTreeHelper.GetParent(from); node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ScrollViewer viewer) return viewer;
        }
        return null;
    }

    private sealed record PendingOffset(double Target, long TickMs);
}
