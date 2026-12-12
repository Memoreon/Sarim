using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Attached behaviour for the random-text confirmation box: no paste, copy, cut, drag-and-drop or
/// context menu, so the unlock text has to be typed by hand.
/// </summary>
public static class NoClipboard
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(NoClipboard), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static readonly CommandBinding[] Blocked =
    [
        new(ApplicationCommands.Paste, (_, e) => e.Handled = true, Refuse),
        new(ApplicationCommands.Copy, (_, e) => e.Handled = true, Refuse),
        new(ApplicationCommands.Cut, (_, e) => e.Handled = true, Refuse),
    ];

    private static void Refuse(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = false;
        e.Handled = true;
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBoxBase box || e.NewValue is not true) return;

        foreach (var binding in Blocked) box.CommandBindings.Add(binding);
        DataObject.AddPastingHandler(box, (_, args) => args.CancelCommand());
        DataObject.AddCopyingHandler(box, (_, args) => args.CancelCommand());
        box.AllowDrop = false;
        box.PreviewDragOver += (_, args) => { args.Effects = DragDropEffects.None; args.Handled = true; };
        box.PreviewDrop += (_, args) => args.Handled = true;
        box.ContextMenu = null;
        box.PreviewMouseRightButtonUp += (_, args) => args.Handled = true;
        // Shift+Insert / Ctrl+Insert go through the same commands, but be explicit about it.
        box.PreviewKeyDown += (_, args) =>
        {
            var mods = Keyboard.Modifiers;
            if ((args.Key == Key.Insert && mods is ModifierKeys.Shift or ModifierKeys.Control) ||
                (args.Key is Key.V or Key.C or Key.X && mods.HasFlag(ModifierKeys.Control)))
                args.Handled = true;
        };
    }
}
