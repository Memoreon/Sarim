using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Keyboard defaults for the in-window <see cref="ContentDialog"/>s (confirmations, rename prompts), registered
/// once at startup: Escape closes the dialog as Cancel, and Enter chooses the default button unless focus is on
/// another button (Enter/Space then press that button, as everywhere in Windows).
/// </summary>
public static class DialogKeys
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(ContentDialog), UIElement.PreviewKeyDownEvent, new KeyEventHandler(OnPreviewKeyDown));
    }

    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not ContentDialog dialog || Keyboard.Modifiers != ModifierKeys.None) return;

        switch (e.Key)
        {
            case Key.Escape:
                dialog.Hide(ContentDialogResult.None);
                e.Handled = true;
                break;

            case Key.Enter when Keyboard.FocusedElement is not ButtonBase:
                var result = dialog.DefaultButton switch
                {
                    ContentDialogButton.Primary when dialog.IsPrimaryButtonEnabled && !string.IsNullOrEmpty(dialog.PrimaryButtonText) => ContentDialogResult.Primary,
                    ContentDialogButton.Secondary when dialog.IsSecondaryButtonEnabled && !string.IsNullOrEmpty(dialog.SecondaryButtonText) => ContentDialogResult.Secondary,
                    _ => (ContentDialogResult?)null,
                };
                if (result is { } chosen)
                {
                    dialog.Hide(chosen);
                    e.Handled = true;
                }
                break;
        }
    }
}
