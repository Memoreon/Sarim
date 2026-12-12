using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Marks a page's main <see cref="ScrollViewer"/>. It can then take keyboard focus (without a focus ring) when
/// the user clicks empty space on the page, so arrow keys, Page Up/Down and Home/End scroll it like any
/// Windows document view; Home/End go to the top/bottom (WPF's default sends them to the left/right edge).
/// <see cref="TryHandleKey"/> lets the window scroll the visible page when focus is elsewhere (e.g. on the
/// navigation pane right after switching pages).
/// </summary>
public static class PageScrollHost
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(PageScrollHost), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer viewer || e.NewValue is not true) return;

        viewer.Focusable = true;
        viewer.FocusVisualStyle = null;
        KeyboardNavigation.SetIsTabStop(viewer, false);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.PanningMode = PanningMode.VerticalOnly;

        viewer.MouseLeftButtonDown += (_, args) =>
        {
            // Only clicks on empty space get here (buttons, lists and text boxes handle their own).
            if (!viewer.IsKeyboardFocusWithin) viewer.Focus();
        };
        viewer.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, args) =>
        {
            if (args.Key is Key.Home or Key.End && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Control
                && !IsTextOrListInput(Keyboard.FocusedElement as DependencyObject))
            {
                if (args.Key == Key.Home) viewer.ScrollToTop(); else viewer.ScrollToBottom();
                args.Handled = true;
            }
        }), handledEventsToo: true);
    }

    /// <summary>
    /// Scrolls the visible page host inside <paramref name="root"/> for a navigation key that nothing else used.
    /// Returns true when it scrolled.
    /// </summary>
    public static bool TryHandleKey(DependencyObject root, Key key)
    {
        if (key is not (Key.PageUp or Key.PageDown or Key.Home or Key.End)) return false;
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Control)) return false;
        if (IsTextOrListInput(Keyboard.FocusedElement as DependencyObject)) return false;
        if (FindVisibleHost(root) is not { } host) return false;

        switch (key)
        {
            case Key.PageUp: host.PageUp(); break;
            case Key.PageDown: host.PageDown(); break;
            case Key.Home: host.ScrollToTop(); break;
            case Key.End: host.ScrollToBottom(); break;
        }
        return true;
    }

    /// <summary>The visible page host in the window, or null.</summary>
    public static ScrollViewer? FindVisibleHost(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is ScrollViewer viewer && GetIsEnabled(viewer)) return viewer;
            if (FindVisibleHost(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>True when the focused element uses navigation keys itself (text entry, lists, drop-downs, tabs).</summary>
    public static bool IsTextOrListInput(DependencyObject? focused)
    {
        for (var node = focused; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            // Selector covers lists, drop-downs and tab strips (Home/End pick their first/last item).
            if (node is TextBoxBase or PasswordBox or Selector or Wpf.Ui.Controls.NumberBox) return true;
            if (node is ScrollViewer viewer && GetIsEnabled(viewer)) return false;
        }
        return false;
    }
}
