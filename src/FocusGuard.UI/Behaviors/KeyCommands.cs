using System.Windows;
using System.Windows.Input;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Binds the Delete key on a list or row to a view-model command (e.g. delete the selected blocklist). The
/// command's own CanExecute and confirmation still apply, so nothing is removed while a lock protects it,
/// and the key is ignored while typing in a text box.
/// </summary>
public static class KeyCommands
{
    public static readonly DependencyProperty DeleteCommandProperty = DependencyProperty.RegisterAttached(
        "DeleteCommand", typeof(ICommand), typeof(KeyCommands), new PropertyMetadata(null, OnDeleteCommandChanged));

    public static readonly DependencyProperty DeleteCommandParameterProperty = DependencyProperty.RegisterAttached(
        "DeleteCommandParameter", typeof(object), typeof(KeyCommands), new PropertyMetadata(null));

    public static ICommand? GetDeleteCommand(DependencyObject d) => (ICommand?)d.GetValue(DeleteCommandProperty);
    public static void SetDeleteCommand(DependencyObject d, ICommand? value) => d.SetValue(DeleteCommandProperty, value);
    public static object? GetDeleteCommandParameter(DependencyObject d) => d.GetValue(DeleteCommandParameterProperty);
    public static void SetDeleteCommandParameter(DependencyObject d, object? value) => d.SetValue(DeleteCommandParameterProperty, value);

    private static void OnDeleteCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element) return;
        element.KeyDown -= OnKeyDown;
        if (e.NewValue is not null) element.KeyDown += OnKeyDown;
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None) return;
        if (sender is not DependencyObject d || GetDeleteCommand(d) is not { } command) return;
        if (e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase) return;

        var parameter = GetDeleteCommandParameter(d);
        if (command.CanExecute(parameter)) command.Execute(parameter);
        e.Handled = true;
    }
}
