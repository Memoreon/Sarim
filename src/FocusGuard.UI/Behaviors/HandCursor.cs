using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Clickable controls (buttons, toggles, check boxes, radio choices, tabs) show the hand cursor on hover.
/// <para>
/// This changes the default value of <see cref="FrameworkElement.Cursor"/> for those types instead of adding
/// implicit styles: an app-level implicit style replaces Wpf.Ui's own style for the type (its BasedOn does not
/// reach Wpf.Ui's theme styles), which drops the Fluent look. A default value leaves every style untouched, and
/// any explicit Cursor still wins. Window caption buttons keep the arrow, as in every Windows app.
/// </para>
/// Must run before the first of these controls is created.
/// </summary>
public static class HandCursor
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;

        Override(typeof(Wpf.Ui.Controls.Button), Cursors.Hand);
        Override(typeof(Wpf.Ui.Controls.ToggleSwitch), Cursors.Hand);
        Override(typeof(CheckBox), Cursors.Hand);
        Override(typeof(RadioButton), Cursors.Hand);
        Override(typeof(TabItem), Cursors.Hand);
        Override(typeof(Wpf.Ui.Controls.TitleBarButton), Cursors.Arrow);
    }

    private static void Override(Type type, Cursor cursor)
    {
        try
        {
            FrameworkElement.CursorProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(cursor));
        }
        catch (ArgumentException)
        {
            // The type already declares its own default; keep it.
        }
    }
}
