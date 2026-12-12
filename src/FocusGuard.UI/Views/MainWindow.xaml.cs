using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using FocusGuard.UI.Services;
using FocusGuard.UI.Views.Pages;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.Views;

/// <summary>
/// Shell window. Closing it hides to the tray; only the tray's Quit exits (and not while Frozen Turkey is on,
/// because this process is what re-locks the screen).
/// </summary>
public partial class MainWindow : FluentWindow
{
    private static readonly BitmapImage ReadyIcon = Load("tray-ready.png");
    private static readonly BitmapImage LockedIcon = Load("tray-locked.png");

    private readonly AppServices? _app;
    private readonly bool _startHidden;
    private bool _quitting;
    private bool? _shownLocked;

    public MainWindow() => InitializeComponent(); // designer only

    public MainWindow(AppServices app, INavigationViewPageProvider pages, ContentDialogService dialogs, SnackbarService snackbar, bool startHidden)
    {
        _app = app;
        _startHidden = startHidden;
        InitializeComponent();

        dialogs.SetDialogHost(DialogHost);
        snackbar.SetSnackbarPresenter(SnackbarPresenter);
        RootNavigation.SetPageProviderService(pages);

        if (startHidden)
        {
            // The tray icon registers when the window loads, so load it off-screen and hide straight away.
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowState = WindowState.Minimized;
        }

        Loaded += OnLoaded;
        app.Monitor.Updated += (_, _) => UpdateConnectionState();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SystemThemeWatcher.Watch(this, WindowBackdropType.Mica, updateAccents: false);
        RootNavigation.Navigate(typeof(DashboardPage));
        if (_startHidden) HideToTray();
    }

    public void ShowFromTray()
    {
        ShowInTaskbar = true;
        ShowActivated = true;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void HideToTray()
    {
        Hide();
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_quitting)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        TrayIcon.Unregister();
        base.OnClosed(e);
    }

    private void UpdateConnectionState()
    {
        if (_app is null) return;
        var status = _app.Monitor.Status;

        ConnectionText.Text = status switch
        {
            null when !_app.Monitor.HasPolled => "Connecting…",
            null => "Service not reachable",
            { AnyLockEnforcing: true } => "Connected, locked",
            _ => "Connected",
        };
        ConnectionDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
            status is null ? "TextFillColorTertiaryBrush" : status.AnyLockEnforcing ? "FgEmberBrush" : "FgPineBrush");

        var locked = status?.AnyLockEnforcing == true;
        if (_shownLocked != locked)
        {
            _shownLocked = locked;
            TrayIcon.Icon = locked ? LockedIcon : ReadyIcon;
            TrayIcon.TooltipText = locked ? "FocusGuard: locked" : "FocusGuard";
        }

        // Quitting would stop the screen re-locking, so Frozen Turkey keeps the app alive.
        TrayQuit.IsEnabled = !(_app.FrozenTurkey.IsFrozenTurkeyActive && _app.FrozenTurkey.CanLockWorkstation);
    }

    private void OnTrayLeftClick(Wpf.Ui.Tray.Controls.NotifyIcon sender, RoutedEventArgs e) => ShowFromTray();

    private void OnTrayOpen(object sender, RoutedEventArgs e) => ShowFromTray();

    private void OnTrayLocks(object sender, RoutedEventArgs e)
    {
        ShowFromTray();
        RootNavigation.Navigate(typeof(LocksPage));
    }

    private void OnTrayQuit(object sender, RoutedEventArgs e)
    {
        _quitting = true;
        Close();
        Application.Current.Shutdown();
    }

    private static BitmapImage Load(string name)
    {
        var image = new BitmapImage(new Uri($"pack://application:,,,/Assets/{name}"));
        image.Freeze();
        return image;
    }
}
