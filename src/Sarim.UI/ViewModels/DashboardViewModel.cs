using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.UI.Services;
using Wpf.Ui.Controls;

namespace Sarim.UI.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private static readonly int[] WorkstationLockPresets = [15, 30, 60, 120];
    private readonly AppServices _app;
    private long? _pomodoroLockId;

    public DashboardViewModel(AppServices app)
    {
        _app = app;
        _app.Monitor.Updated += (_, _) => Refresh();
        _app.Data.Changed += (_, _) => SyncPomodoroList();
        PomodoroMinutes = _app.UiSettings.Current.PomodoroMinutes;
        LocalizationService.Instance.LanguageChanged += (_, _) => Refresh();
        Refresh();
    }

    public ObservableCollection<LockItemViewModel> Locks => _app.Locks.Items;
    public ObservableCollection<BlockList> BlockLists => _app.Data.BlockLists;

    [ObservableProperty] public partial bool IsConnected { get; private set; }
    [ObservableProperty] public partial bool IsLocked { get; private set; }
    [ObservableProperty] public partial string HeroLine { get; private set; } = "";
    [ObservableProperty] public partial string HeroFigure { get; private set; } = "";
    [ObservableProperty] public partial string HeroDetail { get; private set; } = "";

    /// <summary>True when the hero figure is words ("Unlocked", "Until restart") rather than a countdown.</summary>
    [ObservableProperty] public partial bool HeroFigureIsText { get; private set; }

    [ObservableProperty] public partial SessionState State { get; private set; }
    [ObservableProperty] public partial string StateLabel { get; private set; } = "";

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
        StartWorkstationLockCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasLocks));
        State = SessionStates.From(_app.Monitor);
        StateLabel = L.T(State.LabelKey());

        if (status is null)
        {
            IsLocked = false;
            HeroLine = L.T(_app.Monitor.HasPolled ? "Dash.HeroUnreachable" : "Dash.HeroConnecting");
            HeroFigure = "";
            HeroFigureIsText = false;
            HeroDetail = _app.Monitor.HasPolled ? L.T("Dash.HeroUnreachableDetail") : "";
            ActiveLockCount = BlockedToday = BrowsersConnected = "–";
            ActiveLockCaption = BrowsersCaption = WebBlockText = "";
            return;
        }

        var enforcing = status.Locks.Where(l => l.IsEnforcing).ToList();
        var longest = status.LongestEnforcingLock();
        IsLocked = longest is not null;

        if (longest is null)
        {
            HeroLine = L.T(status.WebBlockActive ? "Dash.HeroBlockingOn" : "Dash.HeroIdle");
            HeroFigure = L.T("Dash.HeroUnlocked");
            HeroFigureIsText = true;
            HeroDetail = L.T("Dash.HeroUnlockedDetail");
        }
        else
        {
            var subject = longest.Type == LockType.WorkstationLock ? L.T("Dash.SubjectWorkstation")
                : longest.BlockListId is null ? L.T("Dash.SubjectAll")
                : L.F("Dash.SubjectList", L.Name(_app.Data.BlockListName(longest.BlockListId)));
            HeroLine = L.F(longest.RemainingSeconds is null ? "Dash.HeroLineEnd" : "Dash.HeroLineFor", subject);
            HeroFigure = longest.RemainingSeconds is { } s
                ? L.Clock(TimeSpan.FromSeconds(s))
                : L.T(longest.Type == LockType.Restart ? "Dash.UntilRestart" : "Dash.UntilCode");
            HeroFigureIsText = longest.RemainingSeconds is null;
            HeroDetail = enforcing.Count > 1 ? L.Plural("Dash.ManyLocks", enforcing.Count) : L.T("Dash.OneLock");
        }

        ActiveLockCount = L.N(enforcing.Count);
        ActiveLockCaption = L.Plural("Dash.StatLocksCaption", enforcing.Count);
        BlockedToday = L.N(status.BlockedAttemptsToday);
        var connected = status.Browsers.Count(b => b.Connected);
        BrowsersConnected = L.N(connected);
        BrowsersCaption = status.Browsers.Count == 0
            ? L.T("Dash.BrowsersNone")
            : L.Plural("Dash.BrowsersOf", status.Browsers.Count);
        WebBlockText = L.T(status.WebBlockActive ? "Dash.WebOn" : "Dash.WebOff");

        if (_pomodoroLockId is { } id && !status.Locks.Any(l => l.Id == id && l.IsEnforcing))
        {
            _pomodoroLockId = null;
            _app.Feedback.Success(L.T("Dash.SessionDoneTitle"), L.T("Dash.SessionDoneBody"));
        }
    }

    private bool CanStartPomodoro() => IsConnected && PomodoroList is not null && PomodoroMinutes is >= 1 and <= 180;

    [RelayCommand(CanExecute = nameof(CanStartPomodoro))]
    private async Task StartPomodoroAsync()
    {
        if (PomodoroList is not { } list || PomodoroMinutes is not { } minutes) return;

        var duration = TimeSpan.FromMinutes(Math.Round(minutes));
        var ok = await _app.Feedback.ConfirmAsync(
            L.T("Dash.SessionConfirmTitle"),
            L.F("Dash.SessionConfirmBody", L.Name(list.Name), L.Words(duration)),
            L.T("Dash.StartSession"));
        if (!ok) return;

        await _app.Feedback.TryAsync(async () =>
        {
            var summary = await _app.Client.CreateLockAsync(new CreateLockRequest(LockType.Timer, list.Id, DurationSeconds: duration.TotalSeconds));
            _pomodoroLockId = summary.Id;
            await _app.RefreshAllAsync();
        }, L.T("Dash.SessionStarted"));
    }

    private bool CanStartWorkstationLock() => IsConnected;

    [RelayCommand(CanExecute = nameof(CanStartWorkstationLock))]
    private async Task StartWorkstationLockAsync()
    {
        var minutes = new NumberBox
        {
            Value = 30, Minimum = 5, Maximum = 24 * 60, SmallChange = 5, MaxDecimalPlaces = 0, MinWidth = 160,
            FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left,
        };
        NumberSubstitution.SetSubstitution(minutes, NumberSubstitutionMethod.European);
        var presets = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var preset in WorkstationLockPresets)
        {
            var button = new Wpf.Ui.Controls.Button
            {
                Content = L.Words(TimeSpan.FromMinutes(preset)),
                Margin = new Thickness(0, 0, 8, 8),
                MinWidth = 88,
            };
            button.Click += (_, _) => minutes.Value = preset;
            presets.Children.Add(button);
        }

        var canLock = _app.WorkstationLock.CanLockWorkstation || !_app.Monitor.IsConnected;
        var body = new StackPanel { MaxWidth = 480 };
        body.Children.Add(new System.Windows.Controls.TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 25,
            Text = L.T("Dash.WorkstationLockDialogBody"),
        });
        body.Children.Add(new System.Windows.Controls.TextBlock { Text = L.T("Dash.Minutes"), Margin = new Thickness(0, 16, 0, 6) });
        body.Children.Add(minutes);
        body.Children.Add(presets);
        if (!canLock)
            body.Children.Add(new InfoBar
            {
                IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Informational, Margin = new Thickness(0, 16, 0, 0),
                Title = L.T("Dash.WorkstationLockDevTitle"),
                Message = L.T("Dash.WorkstationLockDevBody"),
            });

        var dialog = new ContentDialog
        {
            Title = L.T("Dash.WorkstationLockDialogTitle"),
            Content = body,
            PrimaryButtonText = L.T("Dash.WorkstationLockConfirm"),
            CloseButtonText = L.T("Common.Cancel"),
            FlowDirection = LocalizationService.Instance.FlowDirection,
            PrimaryButtonAppearance = ControlAppearance.Danger,
        };
        if (await _app.Feedback.Dialogs.ShowAsync(dialog, CancellationToken.None) != ContentDialogResult.Primary) return;
        if (minutes.Value is not { } value || value < 1) return;

        await _app.Feedback.TryAsync(async () =>
        {
            await _app.Client.CreateLockAsync(new CreateLockRequest(LockType.WorkstationLock, DurationSeconds: Math.Round(value) * 60));
            await _app.RefreshAllAsync();
        }, L.T("Dash.WorkstationLockStarted"));
    }
}
