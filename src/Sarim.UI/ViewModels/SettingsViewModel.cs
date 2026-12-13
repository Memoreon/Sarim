using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sarim.Core;
using Sarim.Core.Globalization;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.UI.Services;
using Sarim.UI.Theme;

namespace Sarim.UI.ViewModels;

public sealed record BrowserRow(string Name, bool Connected, string State);

/// <param name="IsTechnical">Paths and version strings render as an LTR island.</param>
public sealed record DiagnosticRow(string Label, string Value, bool IsTechnical = false);

public sealed record ActivityRow(string When, string What, string Kind);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _app;
    private bool _loadingServiceSettings;
    private IReadOnlyList<LogEntry>? _logs;

    public SettingsViewModel(AppServices app)
    {
        _app = app;
        LaunchAtSignIn = StartupRegistration.IsEnabled;
        StartMinimized = app.UiSettings.Current.StartMinimized;
        ExtensionFolder = FindExtensionFolder();
        _app.Monitor.Updated += (_, _) => RefreshFromStatus();
        _app.Monitor.Reconnected += async (_, _) => await LoadServiceSettingsAsync();
        LocalizationService.Instance.LanguageChanged += (_, _) =>
        {
            RefreshFromStatus();
            if (_logs is not null) ShowActivity(_logs);
            OnPropertyChanged(nameof(IsArabicSelected));
            OnPropertyChanged(nameof(IsEnglishSelected));
        };
        RefreshFromStatus();
    }

    // ---- Language and appearance (persisted in the per-user UI settings file) ----

    public bool IsArabicSelected
    {
        get => LocalizationService.Instance.IsArabic;
        set { if (value) SetLanguage(DisplayLanguage.Arabic); }
    }

    public bool IsEnglishSelected
    {
        get => LocalizationService.Instance.IsEnglish;
        set { if (value) SetLanguage(DisplayLanguage.English); }
    }

    private void SetLanguage(DisplayLanguage language)
    {
        if (LocalizationService.Instance.Language == language) return;
        _app.UiSettings.Update(s => s with { Language = DisplayCultures.NameOf(language) });
        LocalizationService.Instance.Apply(language);
    }

    public bool IsThemeSystem { get => SaudiTheme.Mode == AppearanceMode.System; set { if (value) SetAppearance(AppearanceMode.System); } }
    public bool IsThemeLight { get => SaudiTheme.Mode == AppearanceMode.Light; set { if (value) SetAppearance(AppearanceMode.Light); } }
    public bool IsThemeDark { get => SaudiTheme.Mode == AppearanceMode.Dark; set { if (value) SetAppearance(AppearanceMode.Dark); } }

    private void SetAppearance(AppearanceMode mode)
    {
        if (SaudiTheme.Mode == mode) return;
        _app.UiSettings.Update(s => s with { Appearance = mode });
        SaudiTheme.SetMode(mode);
        OnPropertyChanged(nameof(IsThemeSystem));
        OnPropertyChanged(nameof(IsThemeLight));
        OnPropertyChanged(nameof(IsThemeDark));
    }

    public string AppVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

    public string ExtensionId => SarimConstants.ExtensionId;
    public string? ExtensionFolder { get; }
    public bool HasExtensionFolder => ExtensionFolder is not null;

    public ObservableCollection<BrowserRow> Browsers { get; } = [];
    public ObservableCollection<DiagnosticRow> Diagnostics { get; } = [];
    public ObservableCollection<ActivityRow> Activity { get; } = [];

    [ObservableProperty] public partial bool LaunchAtSignIn { get; set; }
    [ObservableProperty] public partial bool StartMinimized { get; set; }

    [ObservableProperty] public partial bool DohEnforcement { get; set; } = true;
    [ObservableProperty] public partial bool CanChangeDoh { get; private set; }
    [ObservableProperty] public partial string DohNote { get; private set; } = "";
    [ObservableProperty] public partial bool IsConnected { get; private set; }

    [ObservableProperty] public partial bool TaskManagerLock { get; set; }
    [ObservableProperty] public partial bool CanChangeTaskManagerLock { get; private set; }
    [ObservableProperty] public partial string TaskManagerNote { get; private set; } = "";

    /// <summary>Last settings read from the service; saves send the whole record so one switch never resets another.</summary>
    private ServiceSettings _serviceSettings = new();

    partial void OnLaunchAtSignInChanged(bool value)
    {
        try
        {
            StartupRegistration.SetEnabled(value);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            _app.Feedback.Problem(L.T("Set.StartupError"), L.T("Set.StartupErrorBody"));
        }
    }

    partial void OnStartMinimizedChanged(bool value) => _app.UiSettings.Update(s => s with { StartMinimized = value });

    partial void OnDohEnforcementChanged(bool value)
    {
        if (_loadingServiceSettings) return;
        _ = SaveDohAsync(value);
    }

    private Task SaveDohAsync(bool value) =>
        SaveServiceSettingsAsync(_serviceSettings with { DohEnforcementEnabled = value }, L.T(value ? "Set.DohOn" : "Set.DohOff"));

    partial void OnTaskManagerLockChanged(bool value)
    {
        if (_loadingServiceSettings) return;
        _ = SaveServiceSettingsAsync(_serviceSettings with { TaskManagerLockEnabled = value },
            L.T(value ? "Set.TaskMgrOn" : "Set.TaskMgrOff"));
    }

    private async Task SaveServiceSettingsAsync(ServiceSettings next, string successMessage)
    {
        var ok = await _app.Feedback.TryAsync(() => _app.Client.SaveSettingsAsync(next), successMessage);
        if (ok) _serviceSettings = next;
        await LoadServiceSettingsAsync(); // show what the service actually has (puts a refused switch back)
    }

    public async Task LoadServiceSettingsAsync()
    {
        try
        {
            var settings = await _app.Client.GetSettingsAsync();
            _loadingServiceSettings = true;
            _serviceSettings = settings;
            DohEnforcement = settings.DohEnforcementEnabled;
            TaskManagerLock = settings.TaskManagerLockEnabled;
        }
        catch (Exception ex) when (ex is ServiceUnavailableException or ServiceRequestException) { }
        finally
        {
            _loadingServiceSettings = false;
        }
        RefreshFromStatus();
    }

    private void RefreshFromStatus()
    {
        var status = _app.Monitor.Status;
        IsConnected = status is not null;

        // Turning protection on is always fine; turning it off waits for every lock to end.
        CanChangeDoh = IsConnected && (!DohEnforcement || status?.AnyLockEnforcing == false);
        DohNote = !IsConnected ? L.T("Set.DohNoteOffline")
            : status!.AnyLockEnforcing && DohEnforcement ? L.T("Set.DohNoteLocked")
            : "";

        // Task Manager lockdown is a strict measure: never applied in Debug builds or with DEV_BYPASS.flag.
        CanChangeTaskManagerLock = IsConnected && (!TaskManagerLock || status?.AnyLockEnforcing == false);
        TaskManagerNote = !IsConnected ? L.T("Set.DohNoteOffline")
            : status!.AnyLockEnforcing && TaskManagerLock ? L.T("Set.TaskMgrNoteLocked")
            : TaskManagerLock && !status.StrictEnforcementAllowed ? L.T("Set.TaskMgrNoteDev")
            : "";

        SyncBrowsers(status);
        SyncDiagnostics(status);
    }

    private void SyncBrowsers(Core.Ipc.ServiceStatus? status)
    {
        var names = new Dictionary<string, string> { ["chrome"] = "Google Chrome", ["edge"] = "Microsoft Edge", ["brave"] = "Brave" };
        var rows = names.Select(kv =>
        {
            var hb = status?.Browsers.FirstOrDefault(b => b.Browser == kv.Key);
            var state = hb switch
            {
                null => L.T("Set.BrowserNotSeen"),
                { Connected: true } => L.T("Set.BrowserOnline"),
                { LastSeenUtc: { } seen } => L.F("Set.BrowserLastSeen", L.Ltr(seen.ToLocalTime().ToString("t", LocalizationService.Instance.Culture))),
                _ => L.T("Set.BrowserOffline"),
            };
            return new BrowserRow(kv.Value, hb?.Connected == true, state);
        }).ToList();

        if (Browsers.SequenceEqual(rows)) return;
        Browsers.Clear();
        foreach (var r in rows) Browsers.Add(r);
    }

    private void SyncDiagnostics(Core.Ipc.ServiceStatus? status)
    {
        var mode = status switch
        {
            null => L.T("Diag.Unknown"),
            { StrictEnforcementAllowed: true } => L.T("Diag.ModeFull"),
            _ when File.Exists(SarimPaths.DevBypassFlagPath) => L.T("Diag.ModeBypass"),
            _ => L.T("Diag.ModeDev"),
        };
#if DEBUG
        var build = L.T("Diag.Debug");
#else
        var build = L.T("Diag.Release");
#endif
        var rows = new List<DiagnosticRow>
        {
            new(L.T("Diag.Service"), status is null ? L.T("Diag.ServiceDown") : L.F("Diag.ServiceUp", L.Ltr(status.ServiceVersion.Split('+')[0]))),
            new(L.T("Diag.Enforcement"), mode),
            new(L.T("Diag.Web"), status is null ? L.T("Diag.Unknown") : L.T(status.WebBlockActive ? "Diag.On" : "Diag.Off")),
            new(L.T("Diag.App"), L.F("Diag.AppVersion", L.Ltr(AppVersion), build)),
            new(L.T("Diag.Data"), status.DisplayDataDirectory(), IsTechnical: true),
            new(L.T("Diag.Kill"), L.T(File.Exists(SarimPaths.DevBypassFlagPath) ? "Diag.FlagPresent" : "Diag.FlagAbsent")),
        };

        if (Diagnostics.SequenceEqual(rows)) return;
        Diagnostics.Clear();
        foreach (var r in rows) Diagnostics.Add(r);
    }

    [RelayCommand]
    private async Task LoadActivityAsync()
    {
        try
        {
            _logs = await _app.Client.GetLogsAsync(40);
            ShowActivity(_logs);
            if (_logs.Count == 0) _app.Feedback.Info(L.T("Set.ShowActivity"), L.T("Set.ActivityEmpty"));
        }
        catch (ServiceUnavailableException)
        {
            _app.Feedback.Problem(L.T("Set.ActivityError"), L.T("Set.ActivityErrorBody"));
        }
    }

    /// <summary>Times use the display culture (Gregorian, Western digits); the stored entries stay UTC.</summary>
    private void ShowActivity(IReadOnlyList<LogEntry> logs)
    {
        var culture = LocalizationService.Instance.Culture;
        Activity.Clear();
        foreach (var e in logs)
        {
            var kind = e.Kind switch
            {
                LogKind.Block => L.T("Log.Block"),
                LogKind.Tamper => L.T("Log.Tamper"),
                _ => L.T("Log.System"),
            };
            Activity.Add(new ActivityRow(e.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", culture), e.Detail, kind));
        }
    }

    [RelayCommand]
    private void CopyExtensionId() => CopyText(ExtensionId, L.T("Set.IdCopied"));

    [RelayCommand]
    private void CopyPairingKey()
    {
        try
        {
            CopyText(File.ReadAllText(SarimPaths.AuthTokenPath).Trim(), L.T("Set.KeyCopied"), L.T("Set.KeyCopiedBody"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _app.Feedback.Problem(L.T("Set.KeyError"), L.F("Set.KeyErrorBody", L.Ltr(SarimPaths.AuthTokenPath)));
        }
    }

    [RelayCommand]
    private void OpenExtensionFolder()
    {
        if (ExtensionFolder is not null) OpenInExplorer(ExtensionFolder);
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        var folder = _app.Monitor.Status.DisplayDataDirectory(); // the folder the running service really uses
        if (Directory.Exists(folder)) OpenInExplorer(folder);
        else _app.Feedback.Info(L.T("Set.NoData"), L.T("Set.NoDataBody"));
    }

    private void CopyText(string text, string title, string message = "")
    {
        try
        {
            Clipboard.SetText(text);
            _app.Feedback.Success(title, message);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            _app.Feedback.Problem(L.T("Set.ClipboardBusy"), L.T("Set.ClipboardBusyBody"));
        }
    }

    private static void OpenInExplorer(string path) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });

    /// <summary>The unpacked extension ships next to the app, or in the repo during development.</summary>
    private static string? FindExtensionFolder()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "Extension");
        if (File.Exists(Path.Combine(bundled, "manifest.json"))) return bundled;

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Sarim.Extension");
            if (File.Exists(Path.Combine(candidate, "manifest.json"))) return candidate;
        }
        return null;
    }
}
