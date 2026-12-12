using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace FocusGuard.UI.Theme;

/// <summary>
/// Follows the Windows light/dark setting and keeps FocusGuard's pine accent and ember lock colour
/// in step with it (the same values as the extension's tokens.css).
/// </summary>
public static class ThemeTokens
{
    private static readonly Color PineLight = Color.FromRgb(0x2B, 0x6B, 0x68);
    private static readonly Color PineDark = Color.FromRgb(0x79, 0xB5, 0xAF);
    private static readonly Color EmberLight = Color.FromRgb(0xA3, 0x49, 0x2C);
    private static readonly Color EmberDark = Color.FromRgb(0xE0, 0x8A, 0x6C);
    private static readonly Color InkLight = Color.FromRgb(0x15, 0x23, 0x2B);
    private static readonly Color InkDark = Color.FromRgb(0xE2, 0xE9, 0xEB);

    public static void Initialize()
    {
        ApplicationThemeManager.ApplySystemTheme(updateAccent: false);
        Apply(ApplicationThemeManager.GetAppTheme());
        ApplicationThemeManager.Changed += (theme, _) => Apply(theme);
    }

    private static void Apply(ApplicationTheme theme)
    {
        var dark = theme == ApplicationTheme.Dark;
        var pine = dark ? PineDark : PineLight;
        var ember = dark ? EmberDark : EmberLight;
        var ink = dark ? InkDark : InkLight;

        ApplicationAccentColorManager.Apply(PineLight, theme);

        var resources = Application.Current.Resources;
        resources["FgPineBrush"] = Frozen(pine);
        resources["FgEmberBrush"] = Frozen(ember);
        resources["FgEmberWashBrush"] = Frozen(ember, dark ? (byte)0x26 : (byte)0x1F);
        resources["FgPineWashBrush"] = Frozen(pine, dark ? (byte)0x1F : (byte)0x14);
        resources["FgGridEmptyBrush"] = Frozen(ink, dark ? (byte)0x14 : (byte)0x0F);
        resources["FgGridLineBrush"] = Frozen(ink, dark ? (byte)0x30 : (byte)0x26);
    }

    private static SolidColorBrush Frozen(Color color, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}
