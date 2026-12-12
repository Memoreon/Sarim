using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;
using FocusGuard.UI.Services;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private static readonly int[] FrozenTurkeyPresets = [15, 30, 60, 120];
    private readonly AppServices _app;
    private long? _pomodoroLockId;

    public DashboardViewModel(AppServices app)
    {
        _app = app;
        _app.Monitor.Updated += (_, _) => Refresh();
        _app.Data.Changed += (_, _) => SyncPomodoroList();
        PomodoroMinutes = _app.UiSettings.Current.PomodoroMinutes;
        Refresh();
    }

    public ObservableCollection<LockItemViewModel> Locks => _app.Locks.Items;
    public ObservableCollection<BlockList> BlockLists => _app.Data.BlockLists;

    [ObservableProperty] public partial bool IsConnected { get; private set; }
    [ObservableProperty] public partial bool IsLocked { get; private set; }
    [ObservableProperty] public partial string HeroLine { get; private set; } = "";
    [ObservableProperty] public partial string HeroFigure { get; private set; } = "";
    [ObservableProperty] public partial string HeroDetail { get; private set; } = "";

    [ObservableProperty] public partial string ActiveLockCount { get; private set; } = "0";
    [ObservableProperty] public partial string ActiveLockCaption { get; private set; } = "";
    [ObservableProperty] public partial string BlockedToday { get; private set; } = "0";
    [ObservableProperty] public partial string BrowsersConnected { get; private set; } = "0";
    [ObservableProperty] public partial string BrowsersCaption { get; private set; } = "";
    [ObservableProperty] public partial string WebBlockText { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartPomodoroCommand))]
    public partial BlockList? PomodoroList { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartPomodoroCommand))]
    public partial double? PomodoroMinutes { get; set; }

    public bool HasLocks => Locks.Count > 0;

    partial void OnPomodoroListChanged(BlockList? value)
    {
        if (value is not null)
            _app.UiSettings.Update(s => s with { PomodoroBlockListId = value.Id });
    }

    partial void OnPomodoroMinutesChanged(double? value)
    {
        if (value is >= 1 and <= 180)
            _app.UiSettings.Update(s => s with { PomodoroMinutes = (int)value.Value });
    }

    private void SyncPomodoroList()
    {
        var wanted = PomodoroList?.Id ?? _app.UiSettings.Current.PomodoroBlockListId;
        PomodoroList = BlockLists.FirstOrDefault(l => l.Id == wanted) ?? BlockLists.FirstOrDefault();
        StartPomodoroCommand.NotifyCanExecuteChanged();
    }

    private void Refresh()
    {
        var status = _app.Monitor.Status;
        IsConnected = status is not null;
        StartPomodoroCommand.NotifyCanExecuteChanged();
        StartFrozenTurkeyCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasLocks));

        if (status is null)
        {
            IsLocked = false;
            HeroLine = _app.Monitor.HasPolled ? "Can't reach the FocusGuard service." : "Connecting to FocusGuard…";
            HeroFigure = "";
            HeroDetail = _app.Monitor.HasPolled
                ? "Blocking carries on as long as the service is installed and running. Open Settings to see diagnostics."
                : "";
            ActiveLockCount = BlockedToday = BrowsersConnected = "–";
            ActiveLockCaption = BrowsersCaption = WebBlockText = "";
            return;
        }

        var enforcing = status.Locks.Where(l => l.IsEnforcing).ToList();
        var longest = status.LongestEnforcingLock();
        IsLocked = longest is not null;

        if (longest is null)
        {
            HeroLine = status.WebBlockActive ? "Blocking is on. Nothing is locked." : "Nothing is blocked or locked right now.";
            HeroFigure = "Unlocked";
            HeroDetail = "You can change or stop any blocklist. Start a focus sprint or lock a blocklist when you want to hold yourself to it.";
        }
        else
        {
            var target = longest.Type == LockType.FrozenTurkey ? "Your PC" : _app.Data.BlockListName(longest.BlockListId);
            var subject = longest.Type == LockType.FrozenTurkey ? "Frozen Turkey is on. Your PC stays locked"
                : longest.BlockListId is null ? "Every blocklist is locked"
                : $"{target} is locked";
            HeroLine = longest.RemainingSeconds is null ? subject + "." : subject + " for";
            HeroFigure = longest.RemainingSeconds is { } s
                ? DurationText.Clock(TimeSpan.FromSeconds(s))
                : longest.Type == LockType.Restart ? "Until restart" : "Until you type the code";
            HeroDetail = enforcing.Count > 1
                ? $"{enforcing.Count} locks are active. Locked blocklists can't be edited, paused or deleted until they end."
                : "Locked blocklists can't be edited, paused or deleted until the lock ends. You can still add more rules.";
        }

        ActiveLockCount = enforcing.Count.ToString();
        ActiveLockCaption = enforcing.Count == 1 ? "lock enforcing" : "locks enforcing";
        BlockedToday = status.BlockedAttemptsToday.ToString("N0");
        var connected = status.Browsers.Count(b => b.Connected);
        BrowsersConnected = connected.ToString();
        BrowsersCaption = status.Browsers.Count == 0
            ? "no browser has checked in yet"
            : $"of {status.Browsers.Count} browsers with the extension online";
        WebBlockText = status.WebBlockActive ? "Web blocking is on" : "Web blocking is off";

        if (_pomodoroLockId is { } id && !status.Locks.Any(l => l.Id == id && l.IsEnforcing))
        {
            _pomodoroLockId = null;
            _app.Feedback.Success("Focus sprint finished", "Take a five-minute break, then start the next one.");
        }
    }

    private bool CanStartPomodoro() => IsConnected && PomodoroList is not null && PomodoroMinutes is >= 1 and <= 180;

    [RelayCommand(CanExecute = nameof(CanStartPomodoro))]
    private async Task StartPomodoroAsync()
    {
        if (PomodoroList is not { } list || PomodoroMinutes is not { } minutes) return;

        var duration = TimeSpan.FromMinutes(Math.Round(minutes));
        var ok = await _app.Feedback.ConfirmAsync(
            "Start a focus sprint?",
            $"{list.Name} will be blocked and locked for {DurationText.Words(duration)}. It can't be stopped early.",
            "Start sprint");
        if (!ok) return;

        await _app.Feedback.TryAsync(async () =>
        {
            var summary = await _app.Client.CreateLockAsync(new CreateLockRequest(LockType.Timer, list.Id, DurationSeconds: duration.TotalSeconds));
            _pomodoroLockId = summary.Id;
            await _app.RefreshAllAsync();
        }, "Focus sprint started");
    }

    private bool CanStartFrozenTurkey() => IsConnected;

    [RelayCommand(CanExecute = nameof(CanStartFrozenTurkey))]
    private async Task StartFrozenTurkeyAsync()
    {
        var minutes = new NumberBox { Value = 30, Minimum = 5, Maximum = 24 * 60, SmallChange = 5, MaxDecimalPlaces = 0, MinWidth = 160 };
        var presets = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var preset in FrozenTurkeyPresets)
        {
            var button = new Wpf.Ui.Controls.Button
            {
                Content = DurationText.Words(TimeSpan.FromMinutes(preset)),
                Margin = new Thickness(0, 0, 8, 0),
            };
            button.Click += (_, _) => minutes.Value = preset;
            presets.Children.Add(button);
        }

        var canLock = _app.FrozenTurkey.CanLockWorkstation || !_app.Monitor.IsConnected;
        var body = new StackPanel { MaxWidth = 460 };
        body.Children.Add(new System.Windows.Controls.TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "Your PC locks right away and locks again every time you sign in, until the time is up. " +
                   "There's no way to end it early.",
        });
        body.Children.Add(new System.Windows.Controls.TextBlock { Text = "Minutes", Margin = new Thickness(0, 16, 0, 6) });
        body.Children.Add(minutes);
        body.Children.Add(presets);
        if (!canLock)
            body.Children.Add(new InfoBar
            {
                IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Informational, Margin = new Thickness(0, 16, 0, 0),
                Title = "Developer mode",
                Message = "The lock will be recorded, but this build won't lock the screen (debug build or DEV_BYPASS.flag).",
            });

        var dialog = new ContentDialog
        {
            Title = "Start Frozen Turkey?",
            Content = body,
            PrimaryButtonText = "Lock my PC",
            CloseButtonText = "Cancel",
            PrimaryButtonAppearance = ControlAppearance.Danger,
        };
        if (await _app.Feedback.Dialogs.ShowAsync(dialog, CancellationToken.None) != ContentDialogResult.Primary) return;
        if (minutes.Value is not { } value || value < 1) return;

        await _app.Feedback.TryAsync(async () =>
        {
            await _app.Client.CreateLockAsync(new CreateLockRequest(LockType.FrozenTurkey, DurationSeconds: Math.Round(value) * 60));
            await _app.RefreshAllAsync();
        }, "Frozen Turkey started");
    }
}
