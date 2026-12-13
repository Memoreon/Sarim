using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Sarim.UI.Theme;

/// <summary>Light, dark, or follow Windows.</summary>
public enum AppearanceMode
{
    System,
    Light,
    Dark,
}

/// <summary>
/// Keeps the Saudi Emerald / Deep Slate overlay (Resources/Themes/SaudiLight|SaudiDark.xaml) in step with the
/// Wpf.Ui theme. The overlay sits after Wpf.Ui's dictionaries in App.xaml and is swapped atomically whenever
/// <see cref="ApplicationThemeManager.Changed"/> fires (manual switch, Windows theme change, or session unlock).
/// The Windows accent is never used: themes apply with <c>updateAccent: false</c> and the brand emerald is
/// re-asserted at application level after every change.
/// </summary>
public static class SaudiTheme
{
    private const string Folder = "pack://application:,,,/Sarim.UI;component/Resources/Themes/";
    private static readonly Color EmeraldLight = Color.FromRgb(0x18, 0x83, 0x54);
    private static readonly Color EmeraldDark = Color.FromRgb(0x34, 0xB8, 0x7A);

    private static ResourceDictionary? _overlay;
    private static ApplicationTheme? _applied;
    private static Window? _watched;

    public static AppearanceMode Mode { get; private set; } = AppearanceMode.System;

    /// <summary>Raised after the light/dark token set has been swapped (custom-drawn controls repaint on it).</summary>
    public static event EventHandler? Applied;

    /// <summary>Call once at startup, before the main window is created.</summary>
    public static void Initialize(AppearanceMode mode)
    {
        ApplicationThemeManager.Changed += (theme, _) => ApplyOverlay(theme);
        // Windows opened later (wizard, unlock, picker) get Wpf.Ui's neutral background on load and again after it
        // (FluentWindow's backdrop handling writes #202020 / #FAFAFA directly); pin them and keep them pinned.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
            GuardCanvas((Window)sender)));
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionUnlock)
                Application.Current?.Dispatcher.BeginInvoke(() => ApplyOverlay(ApplicationThemeManager.GetAppTheme(), force: true));
        };
        SetMode(mode);
    }

    /// <summary>Switches appearance; System follows Windows through <see cref="SystemThemeWatcher"/>.</summary>
    public static void SetMode(AppearanceMode mode)
    {
        Mode = mode;
        if (mode == AppearanceMode.System)
        {
            ApplicationThemeManager.ApplySystemTheme(updateAccent: false);
            if (_watched is not null) SystemThemeWatcher.Watch(_watched, WindowBackdropType.None, updateAccents: false);
        }
        else
        {
            if (_watched is not null) SystemThemeWatcher.UnWatch(_watched);
            ApplicationThemeManager.Apply(mode == AppearanceMode.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
                WindowBackdropType.None, updateAccent: false);
        }
        ApplyOverlay(ApplicationThemeManager.GetAppTheme(), force: true);
    }

    /// <summary>Lets the main window follow Windows' theme while the mode is System.</summary>
    public static void Attach(Window window)
    {
        _watched = window;
        if (Mode == AppearanceMode.System)
            SystemThemeWatcher.Watch(window, WindowBackdropType.None, updateAccents: false);
    }

    private static void ApplyOverlay(ApplicationTheme theme, bool force = false)
    {
        var dark = theme == ApplicationTheme.Dark || theme == ApplicationTheme.HighContrast && IsDarkHighContrast();
        var resolved = dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        if (!force && _applied == resolved) return;

        var resources = Application.Current.Resources;
        var next = new ResourceDictionary { Source = new Uri(Folder + (dark ? "SaudiDark.xaml" : "SaudiLight.xaml"), UriKind.Absolute) };
        var index = _overlay is null ? -1 : resources.MergedDictionaries.IndexOf(_overlay);
        if (index >= 0) resources.MergedDictionaries[index] = next; // one swap, so no frame mixes light and dark
        else resources.MergedDictionaries.Add(next);
        _overlay = next;
        _applied = resolved;

        ApplyAccent(resolved, next);
        PinWindowCanvas();
        // Wpf.Ui's WindowBackgroundManager may repaint windows after Changed returns; re-pin once it has.
        Application.Current.Dispatcher.BeginInvoke(PinWindowCanvas, System.Windows.Threading.DispatcherPriority.Background);
        Applied?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Wpf.Ui writes its neutral theme colour (#202020 / #FAFAFA) straight into each window's Background on every
    /// theme change, which replaces the DynamicResource set in XAML. Point every open window back at the canvas token.
    /// </summary>
    private static void PinWindowCanvas()
    {
        foreach (Window window in Application.Current.Windows)
            window.SetResourceReference(Window.BackgroundProperty, "SarimCanvasBrush");
    }

    private static readonly DependencyPropertyDescriptor BackgroundDescriptor =
        DependencyPropertyDescriptor.FromProperty(System.Windows.Controls.Control.BackgroundProperty, typeof(Window));
    private static readonly HashSet<Window> Guarded = [];

    /// <summary>
    /// Points a window at the canvas token and re-points it whenever something (Wpf.Ui's backdrop code) overwrites
    /// Background with a plain brush, whatever the timing. A resource reference reads back as an expression, not a
    /// Brush, so only foreign writes trigger a re-pin. The hook is removed when the window closes.
    /// </summary>
    private static void GuardCanvas(Window window)
    {
        window.SetResourceReference(Window.BackgroundProperty, "SarimCanvasBrush");
        if (!Guarded.Add(window)) return;

        EventHandler onChanged = (_, _) =>
        {
            if (window.ReadLocalValue(Window.BackgroundProperty) is Brush)
                window.Dispatcher.BeginInvoke(() => window.SetResourceReference(Window.BackgroundProperty, "SarimCanvasBrush"));
        };
        BackgroundDescriptor.AddValueChanged(window, onChanged);
        window.Closed += (_, _) =>
        {
            BackgroundDescriptor.RemoveValueChanged(window, onChanged);
            Guarded.Remove(window);
        };
    }

    /// <summary>
    /// Wpf.Ui derives its accent ramp from the colour it is given and writes it at application level, which beats
    /// merged dictionaries. Give it emerald, then pin the exact brand tokens over the derived ramp.
    /// </summary>
    private static void ApplyAccent(ApplicationTheme theme, ResourceDictionary tokens)
    {
        var emerald = theme == ApplicationTheme.Dark ? EmeraldDark : EmeraldLight;
        ApplicationAccentColorManager.Apply(emerald, theme);

        var primary = (Color)tokens["BrandPrimaryColor"];
        var hover = (Color)tokens["BrandPrimaryHoverColor"];
        var active = (Color)tokens["BrandPrimaryActiveColor"];
        var onPrimary = (Color)tokens["OnBrandPrimaryColor"];

        var app = Application.Current.Resources;
        app["SystemAccentColor"] = primary;
        app["SystemAccentColorPrimary"] = primary;
        app["SystemAccentColorSecondary"] = hover;
        app["SystemAccentColorTertiary"] = active;
        app["AccentFillColorDefault"] = primary;
        app["AccentFillColorSecondary"] = hover;
        app["AccentFillColorTertiary"] = active;
        app["TextOnAccentFillColorPrimary"] = onPrimary;
        app["TextOnAccentFillColorSecondary"] = onPrimary;
        app["SystemAccentBrush"] = Frozen(primary);
        app["AccentFillColorDefaultBrush"] = Frozen(primary);
        app["AccentFillColorSecondaryBrush"] = Frozen(hover);
        app["AccentFillColorTertiaryBrush"] = Frozen(active);
        app["AccentTextFillColorPrimaryBrush"] = Frozen(primary);
        app["AccentTextFillColorSecondaryBrush"] = Frozen(hover);
        app["AccentTextFillColorTertiaryBrush"] = Frozen(active);
        app["TextOnAccentFillColorPrimaryBrush"] = Frozen(onPrimary);
        app["TextOnAccentFillColorSecondaryBrush"] = Frozen(onPrimary);
    }

    private static bool IsDarkHighContrast() => SystemParameters.HighContrast && SystemColors.WindowColor.R < 0x80;

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
