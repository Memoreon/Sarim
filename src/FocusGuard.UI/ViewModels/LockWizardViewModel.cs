using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;
using FocusGuard.UI.Services;

namespace FocusGuard.UI.ViewModels;

public enum LockTargetKind { BlockList, Schedule, Everything }

public enum WizardLockKind { Timer, RandomText, Restart }

public sealed record LockTarget(LockTargetKind Kind, long? BlockListId, long? ScheduleId, string Title, string Detail, bool AlreadyLocked);

public sealed record DurationPreset(string Label, int Minutes);

/// <summary>Four steps: what to lock, how, for how long, then a review that must be acknowledged.</summary>
public sealed partial class LockWizardViewModel : ObservableObject
{
    public const int RandomTextLength = 50;
    public const int StepCount = 4;
    private readonly AppServices _app;

    public LockWizardViewModel(AppServices app)
    {
        _app = app;
        var status = app.Monitor.Status;

        var targets = new List<LockTarget>();
        foreach (var list in app.Data.BlockLists)
        {
            var rules = list.Rules.Count;
            targets.Add(new LockTarget(LockTargetKind.BlockList, list.Id, null, list.Name,
                $"Blocklist with {rules} {(rules == 1 ? "rule" : "rules")}. It blocks for the whole lock, even if it's paused or outside its schedule.",
                !status.IsBlockListEditable(list.Id) && status is not null));
        }
        foreach (var schedule in app.Data.Schedules)
        {
            var listName = app.Data.BlockListName(schedule.BlockListId);
            targets.Add(new LockTarget(LockTargetKind.Schedule, schedule.BlockListId, schedule.Id, schedule.Name,
                $"Schedule for {listName}. The schedule can't be edited and {listName} blocks for the whole lock, not just its scheduled hours.",
                !status.IsBlockListEditable(schedule.BlockListId) && status is not null));
        }
        targets.Add(new LockTarget(LockTargetKind.Everything, null, null, "All blocklists and schedules",
            "Nothing can be edited, paused or deleted. Blocklists keep following their own on/off state and schedules.", false));

        Targets = targets;
        SelectedTarget = targets.FirstOrDefault(t => t.Kind != LockTargetKind.Everything && !t.AlreadyLocked) ?? targets[0];
    }

    public IReadOnlyList<LockTarget> Targets { get; }

    public IReadOnlyList<DurationPreset> Presets { get; } =
    [
        new("30 minutes", 30), new("1 hour", 60), new("2 hours", 120), new("4 hours", 240),
        new("1 day", 1440), new("1 week", 10080),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTargetStep), nameof(IsKindStep), nameof(IsDetailsStep), nameof(IsReviewStep), nameof(StepText), nameof(NextText), nameof(Summary))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(BackCommand))]
    public partial int Step { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial LockTarget? SelectedTarget { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTimer), nameof(IsRandomText), nameof(IsRestart), nameof(ShowsDuration), nameof(AcknowledgeText))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial WizardLockKind Kind { get; set; } = WizardLockKind.Timer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel), nameof(ShowsDuration))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool RandomTextAlsoTimed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial double? Days { get; set; } = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial double? Hours { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial double? Minutes { get; set; } = 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool Acknowledged { get; set; }

    [ObservableProperty] public partial string Error { get; private set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; private set; }

    public bool IsTargetStep => Step == 0;
    public bool IsKindStep => Step == 1;
    public bool IsDetailsStep => Step == 2;
    public bool IsReviewStep => Step == 3;
    public string StepText => $"Step {Step + 1} of {StepCount}";
    public string NextText => IsReviewStep ? "Start lock" : "Next";

    public bool IsTimer { get => Kind == WizardLockKind.Timer; set { if (value) Kind = WizardLockKind.Timer; } }
    public bool IsRandomText { get => Kind == WizardLockKind.RandomText; set { if (value) Kind = WizardLockKind.RandomText; } }
    public bool IsRestart { get => Kind == WizardLockKind.Restart; set { if (value) Kind = WizardLockKind.Restart; } }

    public bool ShowsDuration => Kind == WizardLockKind.Timer || (Kind == WizardLockKind.RandomText && RandomTextAlsoTimed);

    public TimeSpan Duration => TimeSpan.FromDays(Days ?? 0) + TimeSpan.FromHours(Hours ?? 0) + TimeSpan.FromMinutes(Minutes ?? 0);

    public string DurationLabel => Duration > TimeSpan.Zero ? DurationText.Words(Duration) : "Choose how long";

    public string Summary
    {
        get
        {
            var target = SelectedTarget switch
            {
                { Kind: LockTargetKind.Everything } => "All blocklists and schedules",
                { Kind: LockTargetKind.Schedule } t => $"The {t.Title} schedule and {_app.Data.BlockListName(t.BlockListId)}",
                { } t => t.Title,
                null => "",
            };
            var verb = SelectedTarget?.Kind == LockTargetKind.Everything ? "can't be edited" : "will be blocked and can't be edited";
            return Kind switch
            {
                WizardLockKind.Timer => $"{target} {verb} for {DurationText.Words(Duration)}. Nothing ends it early, including restarting or changing the clock.",
                WizardLockKind.Restart => $"{target} {verb} until Windows restarts.",
                WizardLockKind.RandomText when RandomTextAlsoTimed =>
                    $"{target} {verb} for {DurationText.Words(Duration)}. To end it sooner you'll have to type a {RandomTextLength}-character random code by hand.",
                _ => $"{target} {verb} until you type a {RandomTextLength}-character random code by hand. Copy and paste won't work.",
            };
        }
    }

    public string AcknowledgeText => Kind == WizardLockKind.RandomText
        ? "I understand the only way to end it early is typing the code by hand."
        : "I understand I can't end this lock early.";

    public string ResultSummary { get; private set; } = "";

    /// <summary>Raised when the lock was created; the window closes with DialogResult = true.</summary>
    public event EventHandler? Completed;

    private bool CanNext() => !IsBusy && Step switch
    {
        0 => SelectedTarget is not null,
        1 => true,
        2 => !ShowsDuration || (Duration >= TimeSpan.FromMinutes(1) && Duration <= TimeSpan.FromDays(365)),
        3 => Acknowledged,
        _ => false,
    };

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        Error = "";
        if (Step < StepCount - 1)
        {
            if (Step == 2) Acknowledged = false;
            Step++;
            return;
        }
        await CreateAsync();
    }

    private bool CanBack() => Step > 0 && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanBack))]
    private void Back()
    {
        Error = "";
        Step--;
    }

    [RelayCommand]
    private void ApplyPreset(DurationPreset? preset)
    {
        if (preset is null) return;
        var t = TimeSpan.FromMinutes(preset.Minutes);
        Days = t.Days;
        Hours = t.Hours;
        Minutes = t.Minutes;
    }

    private async Task CreateAsync()
    {
        if (SelectedTarget is not { } target) return;

        var request = Kind switch
        {
            WizardLockKind.Timer => new CreateLockRequest(LockType.Timer, target.BlockListId, target.ScheduleId, Duration.TotalSeconds),
            WizardLockKind.Restart => new CreateLockRequest(LockType.Restart, target.BlockListId, target.ScheduleId),
            _ => new CreateLockRequest(LockType.RandomText, target.BlockListId, target.ScheduleId,
                RandomTextAlsoTimed ? Duration.TotalSeconds : null, RandomTextLength),
        };

        IsBusy = true;
        NextCommand.NotifyCanExecuteChanged();
        try
        {
            await _app.Client.CreateLockAsync(request);
            ResultSummary = Summary;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (ServiceUnavailableException)
        {
            Error = "The FocusGuard service isn't reachable, so no lock was created.";
        }
        catch (ServiceRequestException ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
            NextCommand.NotifyCanExecuteChanged();
        }
    }
}
