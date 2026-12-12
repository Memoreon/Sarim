using System.Windows;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Globalization;
using FocusGuard.UI.Services;
using FocusGuard.UI.Theme;
using FocusGuard.UI.ViewModels;
using FocusGuard.UI.Views;
using FocusGuard.UI.Views.Pages;
using Wpf.Ui;

namespace FocusGuard.UI;

public partial class App : Application
{
    private const string InstanceName = @"Local\FocusGuard.UI.Instance";
    private const string ShowSignalName = @"Local\FocusGuard.UI.Show";

    private readonly CancellationTokenSource _shutdown = new();
    private Mutex? _instance;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private FrozenTurkeySessionLocker? _frozenTurkey;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One instance per user session; a second launch just brings the first one forward.
        _instance = new Mutex(initiallyOwned: true, InstanceName, out var isFirst);
        if (!isFirst)
        {
            try { EventWaitHandle.OpenExisting(ShowSignalName).Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogError(args.Exception);
            var rtl = LocalizationService.Instance.IsRightToLeft ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None;
            System.Windows.MessageBox.Show(args.Exception.Message, L.T("App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK, rtl);
            args.Handled = true;
        };
#if DEBUG
        // Surface silent XAML binding failures during development.
        var bindingLog = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusGuard", "binding-errors.log");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(bindingLog)!);
        System.Diagnostics.PresentationTraceSources.Refresh();
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(bindingLog) { TraceOutputOptions = System.Diagnostics.TraceOptions.None });
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
        System.Diagnostics.Trace.AutoFlush = true;
#endif
        // App-wide desktop ergonomics: wheel scroll chaining, text box menus, dialog Enter/Escape.
        Behaviors.ScrollChaining.Register();
        Behaviors.TextEditing.Register();
        Behaviors.DialogKeys.Register();
        Behaviors.HandCursor.Register();
        Behaviors.PopupText.Register();

        var uiSettings = new UiSettingsStore();

        // Arabic (ar-SA, Gregorian calendar, Western digits) unless the user chose English; set before any window exists.
        LocalizationService.Instance.Apply(DisplayCultures.Parse(uiSettings.Current.Language));
        SaudiTheme.Initialize(uiSettings.Current.Appearance);

        var client = ServiceClient.CreateDefault(TimeSpan.FromSeconds(2));
        var monitor = new StatusMonitor(client);
        var data = new DataStore(client);
        var locks = new ActiveLocksModel(monitor, data);
        var dialogs = new ContentDialogService();
        var snackbar = new SnackbarService();
        var feedback = new UiFeedback(dialogs, snackbar);
        _frozenTurkey = new FrozenTurkeySessionLocker(monitor, SystemEnvironmentGuard.CreateDefault());
        var app = new AppServices(client, monitor, data, locks, uiSettings, feedback, _frozenTurkey);

        var settingsVm = new SettingsViewModel(app);
        var pages = new Dictionary<Type, object>
        {
            [typeof(DashboardPage)] = new DashboardPage(new DashboardViewModel(app)),
            [typeof(BlocklistsPage)] = new BlocklistsPage(new BlocklistsViewModel(app)),
            [typeof(SchedulesPage)] = new SchedulesPage(new SchedulesViewModel(app)),
            [typeof(LocksPage)] = new LocksPage(new LocksViewModel(app)),
            [typeof(SettingsPage)] = new SettingsPage(settingsVm),
        };

        var startHidden = e.Args.Contains(StartupRegistration.MinimizedArgument, StringComparer.OrdinalIgnoreCase)
                          || uiSettings.Current.StartMinimized;
        var window = new MainWindow(app, new PageProvider(pages), dialogs, snackbar, startHidden);
        MainWindow = window;
        window.Show();
        SessionEnding += (_, _) => window.SavePlacement();

        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(window.ShowFromTray), null, Timeout.Infinite, executeOnlyOnce: false);

        monitor.Reconnected += async (_, _) => await app.RefreshAllAsync();
        _ = monitor.RunAsync(_shutdown.Token).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    /// <summary>Appends unexpected errors to %LocalAppData%\FocusGuard\ui-errors.log for diagnostics.</summary>
    private static void LogError(Exception ex)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusGuard");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "ui-errors.log"), $"[{DateTimeOffset.Now:O}] {ex}{Environment.NewLine}");
        }
        catch (Exception) { /* logging must never crash the app */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shutdown.Cancel();
        _showWait?.Unregister(null);
        _showSignal?.Dispose();
        _frozenTurkey?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
