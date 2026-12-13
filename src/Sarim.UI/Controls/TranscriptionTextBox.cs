using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Sarim.UI.Controls;

/// <summary>
/// Text box for typing the random unlock text by hand. Compared with a plain <see cref="TextBox"/>:
/// <list type="bullet">
/// <item>its automation peer has no Value pattern, so UI Automation clients cannot fill it with <c>SetValue()</c>;</item>
/// <item>any edit that inserts more than one character at once (paste, drop, IME commit, injected text) is undone.</item>
/// </list>
/// Clipboard, drag-and-drop and context menu are blocked separately by <c>NoClipboard</c>; IME is turned off in XAML.
/// It keeps the app's Fluent text box style by pointing its <see cref="System.Windows.FrameworkElement.Style"/> at the
/// implicit <see cref="TextBox"/> style, so no new implicit style is needed.
/// </summary>
public sealed class TranscriptionTextBox : TextBox
{
    private string _accepted = string.Empty;
    private bool _reverting;

    public TranscriptionTextBox()
    {
        SetResourceReference(StyleProperty, typeof(TextBox));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NoValueTextBoxAutomationPeer(this);

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        if (_reverting)
            return;

        var text = Text;
        if (IsBulkInsert(e, _accepted, text))
        {
            var caret = Math.Min(CaretIndex, _accepted.Length);
            _reverting = true;
            try
            {
                Text = _accepted;
                CaretIndex = Math.Min(caret, _accepted.Length);
            }
            finally
            {
                _reverting = false;
            }
            e.Handled = true;
            return;
        }

        _accepted = text;
        base.OnTextChanged(e);
    }

    /// <summary>True when an edit added more than one character in one step (only typing one key at a time is allowed).</summary>
    internal static bool IsBulkInsert(TextChangedEventArgs e, string previous, string current)
    {
        // Changes are only recorded when undo is on, so also compare lengths (undo is off on the unlock box).
        foreach (var change in e.Changes)
        {
            if (change.AddedLength > 1)
                return true;
        }
        return current.Length - previous.Length > 1;
    }

    /// <summary>A text box peer without <see cref="PatternInterface.Value"/>, so <c>IValueProvider.SetValue</c> is unavailable.</summary>
    private sealed class NoValueTextBoxAutomationPeer(TextBox owner) : TextBoxAutomationPeer(owner)
    {
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? null : base.GetPattern(patternInterface);
    }
}
