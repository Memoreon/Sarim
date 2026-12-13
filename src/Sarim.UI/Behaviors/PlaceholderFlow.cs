using System.Windows;
using System.Windows.Controls;

namespace Sarim.UI.Behaviors;

/// <summary>
/// Gives a WPF-UI text box's placeholder its own flow direction, so an input that must stay left-to-right
/// (domains, paths) can still show an Arabic hint in right-to-left order. WPF's text stack ignores the Unicode
/// isolate and embedding characters, so in an LTR box "مثال: reddit.com" otherwise puts the colon on the wrong
/// side of the Arabic word. Only the placeholder element changes; typed text keeps the box's own direction.
/// </summary>
public static class PlaceholderFlow
{
    // x:Name of the placeholder TextBlock in the WPF-UI TextBox template.
    private const string PlaceholderPartName = "PlaceholderTextBox";

    public static readonly DependencyProperty FlowDirectionProperty = DependencyProperty.RegisterAttached(
        "FlowDirection", typeof(FlowDirection?), typeof(PlaceholderFlow), new PropertyMetadata(null, OnFlowDirectionChanged));

    public static FlowDirection? GetFlowDirection(DependencyObject d) => (FlowDirection?)d.GetValue(FlowDirectionProperty);
    public static void SetFlowDirection(DependencyObject d, FlowDirection? value) => d.SetValue(FlowDirectionProperty, value);

    private static void OnFlowDirectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Control control) return;
        control.Loaded -= OnLoaded;
        if (e.NewValue is not null) control.Loaded += OnLoaded;
        Apply(control);
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => Apply((Control)sender);

    private static void Apply(Control control)
    {
        control.ApplyTemplate();
        if (control.Template?.FindName(PlaceholderPartName, control) is not FrameworkElement placeholder) return;

        if (GetFlowDirection(control) is { } direction) placeholder.FlowDirection = direction;
        else placeholder.ClearValue(FrameworkElement.FlowDirectionProperty);
    }
}
