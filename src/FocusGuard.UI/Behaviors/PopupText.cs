using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FocusGuard.UI.Services;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Tooltips and context menus open in detached popups that don't inherit the window's font or reading
/// direction. This gives each one the app font and the current UI direction as it opens.
/// <para>
/// It replaces app-level implicit ToolTip/ContextMenu styles: those replaced Wpf.Ui's Fluent styles for the
/// two types (their BasedOn did not reach Wpf.Ui's styles), so tooltips and menus drew as stock white boxes.
/// </para>
/// </summary>
public static class PopupText
{
    private const double ToolTipFontSize = 13;
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnOpened));
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(OnOpened));
    }

    private static void OnOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not Control popup) return;
        Apply(popup);
        if (popup is ToolTip && popup.ReadLocalValue(Control.FontSizeProperty) == DependencyProperty.UnsetValue)
            popup.FontSize = ToolTipFontSize;
    }

    /// <summary>Sets the app font and the UI reading direction on a popup control (also used when menus are built).</summary>
    public static void Apply(Control popup)
    {
        if (Application.Current?.TryFindResource("AppArabicFont") is FontFamily font) popup.FontFamily = font;
        popup.FlowDirection = LocalizationService.Instance.FlowDirection;
    }
}
