using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace FocusGuard.UI.Behaviors;

/// <summary>
/// Standard text-editing ergonomics for every text box in the app, registered once at startup: a right-click
/// menu in the UI language (Cut / Copy / Paste / Select all) wired to the built-in clipboard commands, so the
/// same Ctrl+X/C/V/A/Z shortcuts and read-only rules apply. Boxes marked <see cref="NoClipboard"/> (the unlock
/// confirmation) are left alone so that hardening stays intact.
/// </summary>
public static class TextEditing
{
    private static readonly object MenuTag = new();
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(TextBoxBase), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnTextBoxLoaded));
    }

    private static void OnTextBoxLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBoxBase box || NoClipboard.GetIsEnabled(box)) return;
        if (box.ContextMenu?.Tag == MenuTag) return;
        box.ContextMenu = CreateMenu(box);
    }

    private static ContextMenu CreateMenu(TextBoxBase box)
    {
        var menu = new ContextMenu { Tag = MenuTag };
        menu.Items.Add(CommandItem(ApplicationCommands.Cut, "Edit.Cut", box));
        menu.Items.Add(CommandItem(ApplicationCommands.Copy, "Edit.Copy", box));
        menu.Items.Add(CommandItem(ApplicationCommands.Paste, "Edit.Paste", box));
        menu.Items.Add(new Separator());
        menu.Items.Add(CommandItem(ApplicationCommands.SelectAll, "Edit.SelectAll", box));
        return menu;
    }

    private static MenuItem CommandItem(RoutedUICommand command, string headerKey, IInputElement target)
    {
        var item = new MenuItem { Command = command, CommandTarget = target };
        item.SetResourceReference(HeaderedItemsControl.HeaderProperty, headerKey);
        return item;
    }

    /// <summary>Copies text to the clipboard; returns false if another app is holding the clipboard.</summary>
    public static bool TryCopy(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}

/// <summary>
/// Makes a read-only technical readout (a URL, an .exe path, an ID) copyable: right-click offers "Copy" in the
/// UI language. Text blocks can't take focus, so this is the Windows-standard way to copy them.
/// </summary>
public static class CopyableText
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(CopyableText), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block || e.NewValue is not true) return;

        var copy = new MenuItem();
        copy.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Edit.Copy");
        copy.Click += (_, _) => TextEditing.TryCopy(block.Text);
        block.ContextMenu = new ContextMenu { Items = { copy } };
    }
}
