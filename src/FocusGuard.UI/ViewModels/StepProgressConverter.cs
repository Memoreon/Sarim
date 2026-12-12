using System.Globalization;
using System.Windows.Data;

namespace FocusGuard.UI.ViewModels;

/// <summary>Zero-based wizard step to a one-based progress value.</summary>
public sealed class StepProgressConverter : IValueConverter
{
    public static StepProgressConverter Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int step ? step + 1d : 0d;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
