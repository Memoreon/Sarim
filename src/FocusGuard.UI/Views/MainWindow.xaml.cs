using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Imaging;
using FocusGuard.Core.Ipc;
using FocusGuard.UI.Services;
using FocusGuard.UI.Theme;
using FocusGuard.UI.Views.Pages;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.Views;

/// <summary>
/// Shell window. Closing it hides to the tray; only the tray's Exit quits (and not while Frozen Turkey is on,
/// because this process is what re-locks the screen). The tray menu and tooltip follow the UI language.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private static readonly BitmapImage ReadyIcon = Load("tray-ready.png");
    private static readonly BitmapImage LockedIcon = Load("tray-locked.png");

    private readonly AppServices? _app;
    private readonly bool _startHidden;
    private bool _quitting;
    private SessionState? _shownState;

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
        app.Data.Changed += (_, _) => UpdateConnectionState();
        LocalizationService.Instance.LanguageChanged += (_, _) =>
        {
            _shownState = null; // re-render tooltip text in the new language
            UpdateConnectionState();
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SaudiTheme.Attach(this);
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
        var state = SessionStates.From(_app.Monitor);

        ConnectionText.Text = status switch
        {
            null when !_app.Monitor.HasPolled => L.T("Conn.Connecting"),
            null => L.T("Conn.Unreachable"),
            { AnyLockEnforcing: true } => L.T("Conn.Locked"),
            _ => L.T("Conn.Connected"),
        };
        var (surface, accent, text) = state.PillBrushKeys();
        ConnectionPill.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, surface);
        ConnectionDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, accent);
        ConnectionText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, text);

        var stateLabel = L.T(state.LabelKey());
        TrayStatus.Header = L.F("Tray.StatusFormat", stateLabel);
        if (_shownState != state)
        {
            _shownState = state;
            TrayIcon.Icon = state == SessionState.Locked ? LockedIcon : ReadyIcon;
            TrayIcon.TooltipText = state is SessionState.Locked or SessionState.Protected
                ? L.F("Tray.TooltipFormat", stateLabel)
                : L.T("Tray.Tooltip");
        }

        // Pausing is only offered when nothing is locked (strict locks are never side-stepped from the tray).
        TrayPause.IsEnabled = status is { AnyLockEnforcing: false } && _app.Data.BlockLists.Any(l => l.Enabled);

        // Quitting would stop the screen re-locking, so Frozen Turkey keeps the app alive.
        TrayQuit.IsEnabled = !(_app.FrozenTurkey.IsFrozenTurkeyActive && _app.FrozenTurkey.CanLockWorkstation);
    }

    private void OnTrayLeftClick(Wpf.Ui.Tray.Controls.NotifyIcon sender, RoutedEventArgs e) => ShowFromTray();

    private void OnTrayOpen(object sender, RoutedEventArgs e) => ShowFromTray();

    private void OnTrayStatus(object sender, RoutedEventArgs e)
    {
        ShowFromTray();
        RootNavigation.Navigate(typeof(DashboardPage));
    }

    /// <summary>Switches off every blocklist that is on and not covered by a lock, after a confirmation.</summary>
    private async void OnTrayPause(object sender, RoutedEventArgs e)
    {
        if (_app is null) return;
        ShowFromTray();
        var status = _app.Monitor.Status;
        if (status is null || status.AnyLockEnforcing) return;

        var targets = _app.Data.BlockLists.Where(l => l.Enabled && status.IsBlockListEditable(l.Id)).ToList();
        if (targets.Count == 0)
        {
            _app.Feedback.Info(L.T("Pause.Nothing"), L.T("Pause.NothingBody"));
            return;
        }
        if (!await _app.Feedback.ConfirmAsync(L.T("Pause.ConfirmTitle"), L.T("Pause.ConfirmBody"), L.T("Pause.Confirm")))
            return;

        await _app.Feedback.TryAsync(async () =>
        {
            foreach (var list in targets)
                await _app.Client.SetBlockListEnabledAsync(list.Id, false);
        }, L.T("Pause.Done"));
        await _app.RefreshAllAsync();
    }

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
