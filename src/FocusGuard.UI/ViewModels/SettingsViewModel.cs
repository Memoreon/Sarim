using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.Core;
using FocusGuard.Core.Models;
using FocusGuard.UI.Services;

namespace FocusGuard.UI.ViewModels;

public sealed record BrowserRow(string Name, bool Connected, string State);

public sealed record DiagnosticRow(string Label, string Value);

public sealed record ActivityRow(string When, string What, string Kind);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _app;
    private bool _loadingServiceSettings;

    public SettingsViewModel(AppServices app)
    {
        _app = app;
        LaunchAtSignIn = StartupRegistration.IsEnabled;
        StartMinimized = app.UiSettings.Current.StartMinimized;
        ExtensionFolder = FindExtensionFolder();
        _app.Monitor.Updated += (_, _) => RefreshFromStatus();
        _app.Monitor.Reconnected += async (_, _) => await LoadServiceSettingsAsync();
        RefreshFromStatus();
    }

    public string ExtensionId => FocusGuardConstants.ExtensionId;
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

    partial void OnLaunchAtSignInChanged(bool value)
    {
        try
        {
            StartupRegistration.SetEnabled(value);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            _app.Feedback.Problem("Couldn't change startup", "Windows refused to update the sign-in startup entry.");
        }
    }

    partial void OnStartMinimizedChanged(bool value) => _app.UiSettings.Update(s => s with { StartMinimized = value });

    partial void OnDohEnforcementChanged(bool value)
    {
        if (_loadingServiceSettings) return;
        _ = SaveDohAsync(value);
    }

    private async Task SaveDohAsync(bool value)
    {
        var ok = await _app.Feedback.TryAsync(() => _app.Client.SaveSettingsAsync(new ServiceSettings { DohEnforcementEnabled = value }),
            value ? "Secure DNS will be turned off during web blocks" : "Browsers keep their own secure DNS setting");
        if (!ok) await LoadServiceSettingsAsync(); // put the switch back where the service has it
    }

    public async Task LoadServiceSettingsAsync()
    {
        try
        {
            var settings = await _app.Client.GetSettingsAsync();
            _loadingServiceSettings = true;
            DohEnforcement = settings.DohEnforcementEnabled;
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
        DohNote = !IsConnected ? "Connect to the FocusGuard service to change this."
            : status!.AnyLockEnforcing && DohEnforcement ? "A lock is active, so this stays on until it ends."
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
                null => "Not seen yet",
                { Connected: true } => "Extension online",
                { LastSeenUtc: { } seen } => $"Last seen {seen.ToLocalTime():t}",
                _ => "Offline",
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
            null => "Unknown",
            { StrictEnforcementAllowed: true } => "Full: blocking and anti-bypass protection",
            _ when File.Exists(FocusGuardPaths.DevBypassFlagPath) => "Paused by DEV_BYPASS.flag: nothing is enforced",
            _ => "Developer: blocking only, anti-bypass protection off",
        };
#if DEBUG
        const string build = "Debug";
#else
        const string build = "Release";
#endif
        var rows = new List<DiagnosticRow>
        {
            new("Service", status is null ? "Not reachable over the named pipe" : $"Connected, version {status.ServiceVersion.Split('+')[0]}"),
            new("Enforcement", mode),
            new("Web blocking", status is null ? "Unknown" : status.WebBlockActive ? "On" : "Off"),
            new("Desktop app", $"{Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)} ({build} build)"),
            new("Data folder", FocusGuardPaths.DataDirectory),
            new("Developer kill switch", File.Exists(FocusGuardPaths.DevBypassFlagPath) ? "DEV_BYPASS.flag is present" : "Not present"),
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
            var logs = await _app.Client.GetLogsAsync(40);
            Activity.Clear();
            foreach (var e in logs)
                Activity.Add(new ActivityRow(e.TimestampUtc.ToLocalTime().ToString("g"), e.Detail, e.Kind.ToString()));
        }
        catch (ServiceUnavailableException)
        {
            _app.Feedback.Problem("FocusGuard service isn't running", "Recent activity comes from the service.");
        }
    }

    [RelayCommand]
    private void CopyExtensionId() => CopyText(ExtensionId, "Extension ID copied");

    [RelayCommand]
    private void CopyPairingKey()
    {
        try
        {
            CopyText(File.ReadAllText(FocusGuardPaths.AuthTokenPath).Trim(), "Pairing key copied",
                "Paste it into the extension popup, then clear your clipboard.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _app.Feedback.Problem("Couldn't read the pairing key",
                $"It's created by the service at {FocusGuardPaths.AuthTokenPath}. Usually browsers pick it up automatically.");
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
        if (Directory.Exists(FocusGuardPaths.DataDirectory)) OpenInExplorer(FocusGuardPaths.DataDirectory);
        else _app.Feedback.Info("No data folder yet", "The service creates it the first time it runs.");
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
            _app.Feedback.Problem("Clipboard is busy", "Another app is using the clipboard. Try again.");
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
            var candidate = Path.Combine(dir.FullName, "src", "FocusGuard.Extension");
            if (File.Exists(Path.Combine(candidate, "manifest.json"))) return candidate;
        }
        return null;
    }
}
