using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Sarim.Core.Desktop;
using Sarim.UI.Behaviors;
using System.Windows.Media.Imaging;
using Sarim.Core.Ipc;
using Sarim.UI.Services;
using Sarim.UI.Theme;
using Sarim.UI.Views.Pages;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Sarim.UI.Views;

/// <summary>
/// Shell window. Closing it hides to the tray; only the tray's Exit quits (and not while Workstation Lock is on,
/// because this process is what re-locks the screen). The tray menu and tooltip follow the UI language.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private static readonly BitmapImage ReadyIcon = Load("tray-ready.png");
    private static readonly BitmapImage LockedIcon = Load("tray-locked.png");

    private readonly AppServices? _app;
    private readonly bool _startHidden;
    private bool _quitting;
    private bool _restoreMaximized;
    private SessionState? _shownState;
    private readonly PageProvider? _pages;

    public MainWindow() => InitializeComponent(); // designer only

    public MainWindow(AppServices app, INavigationViewPageProvider pages, ContentDialogService dialogs, SnackbarService snackbar, bool startHidden)
    {
        _app = app;
        _startHidden = startHidden;
        InitializeComponent();

        dialogs.SetDialogHost(DialogHost);
        snackbar.SetSnackbarPresenter(SnackbarPresenter);
        RootNavigation.SetPageProviderService(pages);
        _pages = pages as PageProvider;
        BindPageDirections();
        RestorePlacement(app.UiSettings.Current.Window);

        if (startHidden)
        {
            // The tray icon registers when the window loads, so load it off-screen and hide straight away.
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowState = WindowState.Minimized;
        }
        else if (_restoreMaximized)
        {
            WindowState = WindowState.Maximized;
        }

        // Page Up/Down and Home/End scroll the visible page even when focus is on the navigation pane.
        AddHandler(KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (!e.Handled && PageScrollHost.TryHandleKey(RootNavigation, e.Key)) e.Handled = true;
        }));

        Loaded += OnLoaded;
        app.Monitor.Updated += (_, _) => UpdateConnectionState();
        app.Data.Changed += (_, _) => UpdateConnectionState();
        LocalizationService.Instance.LanguageChanged += (_, _) =>
        {
            _shownState = null; // re-render tooltip text in the new language
            UpdateConnectionState();
            RefreshPageDirections();
        };
    }

    /// <summary>
    /// Pages are cached and live outside the visual tree while hidden, so each one is bound straight to this
    /// window's direction (which follows the UI language) instead of relying on inheritance through the frame.
    /// </summary>
    private void BindPageDirections()
    {
        if (_pages is null) return;
        foreach (var page in _pages.Pages.OfType<FrameworkElement>())
            page.SetBinding(FlowDirectionProperty, new System.Windows.Data.Binding(nameof(FlowDirection)) { Source = this });
    }

    /// <summary>
    /// After a live language switch: re-assert every cached page's binding, then clear any direction a host
    /// between the shown page and the navigation view still holds locally, so the page re-lays out mirrored.
    /// </summary>
    private void RefreshPageDirections()
    {
        BindPageDirections();
        foreach (var page in Descendants<System.Windows.Controls.Page>(RootNavigation))
        {
            for (var node = System.Windows.Media.VisualTreeHelper.GetParent(page); node is not null && node != RootNavigation;
                 node = System.Windows.Media.VisualTreeHelper.GetParent(node))
            {
                if (node.ReadLocalValue(FlowDirectionProperty) is FlowDirection) node.ClearValue(FlowDirectionProperty);
            }
            page.InvalidateMeasure();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            else foreach (var nested in Descendants<T>(child)) yield return nested;
        }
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
        if (WindowState == WindowState.Minimized) WindowState = _restoreMaximized ? WindowState.Maximized : WindowState.Normal;
        Activate();
    }

    private void HideToTray()
    {
        SavePlacement();
        Hide();
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized) WindowState = _restoreMaximized ? WindowState.Maximized : WindowState.Normal;
    }

    /// <summary>Puts the window where it was last time, moved fully onto a connected screen.</summary>
    private void RestorePlacement(WindowPlacement? saved)
    {
        if (saved is null) return;
        if (WindowPlacementMath.Fit(saved, ScreenAreas.GetWorkAreas(), MinWidth, MinHeight) is not { } fitted) return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = fitted.Left;
        Top = fitted.Top;
        Width = fitted.Width;
        Height = fitted.Height;
        _restoreMaximized = fitted.Maximized;
    }

    /// <summary>Remembers the restored bounds (not the maximized ones) and whether the window was maximized.</summary>
    public void SavePlacement()
    {
        if (_app is null || !IsLoaded || !IsVisible || WindowState == WindowState.Minimized) return;
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (bounds.IsEmpty || !(bounds.Width > 0) || !(bounds.Height > 0)) return;

        _restoreMaximized = WindowState == WindowState.Maximized;
        var placement = new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, _restoreMaximized);
        if (placement != _app.UiSettings.Current.Window)
            _app.UiSettings.Update(s => s with { Window = placement });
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
        TrayStatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, accent);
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

        // Quitting would stop the screen re-locking, so Workstation Lock keeps the app alive.
        TrayQuit.IsEnabled = !(_app.WorkstationLock.IsWorkstationLockActive && _app.WorkstationLock.CanLockWorkstation);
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
        SavePlacement();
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
