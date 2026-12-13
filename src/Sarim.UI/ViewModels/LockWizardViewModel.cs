using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sarim.Core.Desktop;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.UI.Services;

namespace Sarim.UI.ViewModels;

public enum LockTargetKind { BlockList, Schedule, Everything }

public enum WizardLockKind { Timer, RandomText, Restart }

public sealed record LockTarget(LockTargetKind Kind, long? BlockListId, long? ScheduleId, string Title, string Detail, bool AlreadyLocked);

public sealed record DurationPreset(string Label, int Minutes);

/// <summary>
/// Four steps: what to lock, how, for how long, then a review that must be acknowledged. Opened from a
/// "Kinds of lock" card the kind is preselected and its step is skipped (<see cref="LockWizardFlow"/>).
/// </summary>
public sealed partial class LockWizardViewModel : ObservableObject
{
    public const int RandomTextLength = 50;
    private readonly AppServices _app;

    public LockWizardViewModel(AppServices app, WizardLockKind? preselectedKind = null)
    {
        _app = app;
        if (preselectedKind is { } kind)
        {
            Kind = kind;
            KindPreselected = true;
        }
        var status = app.Monitor.Status;

        var targets = new List<LockTarget>();
        foreach (var list in app.Data.BlockLists)
        {
            targets.Add(new LockTarget(LockTargetKind.BlockList, list.Id, null, list.Name,
                L.Plural("Wiz.TargetListDetail", list.Rules.Count),
                !status.IsBlockListEditable(list.Id) && status is not null));
        }
        foreach (var schedule in app.Data.Schedules)
        {
            var listName = app.Data.BlockListName(schedule.BlockListId);
            targets.Add(new LockTarget(LockTargetKind.Schedule, schedule.BlockListId, schedule.Id, schedule.Name,
                L.F("Wiz.TargetScheduleDetail", L.Name(listName)),
                !status.IsBlockListEditable(schedule.BlockListId) && status is not null));
        }
        targets.Add(new LockTarget(LockTargetKind.Everything, null, null, L.T("Wiz.TargetAll"), L.T("Wiz.TargetAllDetail"), false));

        Targets = targets;
        SelectedTarget = targets.FirstOrDefault(t => t.Kind != LockTargetKind.Everything && !t.AlreadyLocked) ?? targets[0];
    }

    public IReadOnlyList<LockTarget> Targets { get; }

    public IReadOnlyList<DurationPreset> Presets { get; } =
    [
        Preset(30), Preset(60), Preset(120), Preset(240), Preset(1440),
        new(L.T("Wiz.PresetWeek"), 10080),
    ];

    private static DurationPreset Preset(int minutes) => new(L.Words(TimeSpan.FromMinutes(minutes)), minutes);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTargetStep), nameof(IsKindStep), nameof(IsDetailsStep), nameof(IsReviewStep), nameof(StepText), nameof(StepNumber), nameof(NextText), nameof(Summary))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(BackCommand))]
    public partial int Step { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial LockTarget? SelectedTarget { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTimer), nameof(IsRandomText), nameof(IsRestart), nameof(ShowsDuration), nameof(AcknowledgeText), nameof(DurationOutOfRange))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial WizardLockKind Kind { get; set; } = WizardLockKind.Timer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel), nameof(ShowsDuration), nameof(DurationOutOfRange))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool RandomTextAlsoTimed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel), nameof(DurationOutOfRange), nameof(DurationMinutes))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial double? Days { get; set; } = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel), nameof(DurationOutOfRange), nameof(DurationMinutes))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial double? Hours { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationLabel), nameof(DurationOutOfRange), nameof(DurationMinutes))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial double? Minutes { get; set; } = 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool Acknowledged { get; set; }

    [ObservableProperty] public partial string Error { get; private set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; private set; }

    /// <summary>True when opened from a "Kinds of lock" card: the kind step is skipped.</summary>
    public bool KindPreselected { get; }

    public bool IsTargetStep => Step == LockWizardFlow.TargetStep;
    public bool IsKindStep => Step == LockWizardFlow.KindStep;
    public bool IsDetailsStep => Step == LockWizardFlow.DetailsStep;
    public bool IsReviewStep => Step == LockWizardFlow.ReviewStep;

    /// <summary>One-based visible step, also the progress bar value.</summary>
    public int StepNumber => LockWizardFlow.DisplayNumber(Step, KindPreselected);
    public int StepTotal => LockWizardFlow.VisibleStepCount(KindPreselected);

    public string StepText => KindPreselected
        ? L.F("Wiz.StepWithKind", StepNumber, StepTotal, L.T(KindTitleKey))
        : L.F("Wiz.Step", StepNumber, StepTotal);

    private string KindTitleKey => Kind switch
    {
        WizardLockKind.Timer => "Locks.KindTimer",
        WizardLockKind.RandomText => "Locks.KindRandom",
        _ => "Locks.KindRestart",
    };
    public string NextText => L.T(IsReviewStep ? "Wiz.Start" : "Common.Next");

    public bool IsTimer { get => Kind == WizardLockKind.Timer; set { if (value) Kind = WizardLockKind.Timer; } }
    public bool IsRandomText { get => Kind == WizardLockKind.RandomText; set { if (value) Kind = WizardLockKind.RandomText; } }
    public bool IsRestart { get => Kind == WizardLockKind.Restart; set { if (value) Kind = WizardLockKind.Restart; } }

    public bool ShowsDuration => Kind == WizardLockKind.Timer || (Kind == WizardLockKind.RandomText && RandomTextAlsoTimed);

    public TimeSpan Duration => TimeSpan.FromDays(Days ?? 0) + TimeSpan.FromHours(Hours ?? 0) + TimeSpan.FromMinutes(Minutes ?? 0);

    /// <summary>The chosen duration in whole minutes; the preset chip with the same length is highlighted.</summary>
    public int DurationMinutes => (int)Math.Round(Duration.TotalMinutes);

    public string DurationLabel => Duration > TimeSpan.Zero ? L.Words(Duration) : L.T("Wiz.ChooseHowLong");

    /// <summary>Shown under the duration inputs when the value is outside 1 minute – 365 days.</summary>
    public bool DurationOutOfRange => ShowsDuration && (Duration < TimeSpan.FromMinutes(1) || Duration > TimeSpan.FromDays(365));

    public string Summary
    {
        get
        {
            var target = SelectedTarget switch
            {
                { Kind: LockTargetKind.Everything } => L.T("Wiz.TargetAll"),
                { Kind: LockTargetKind.Schedule } t => L.F("Wiz.TargetSchedule", L.Name(t.Title), L.Name(_app.Data.BlockListName(t.BlockListId))),
                { } t => L.F("Wiz.TargetList", L.Name(t.Title)),
                null => "",
            };
            // "Edit" variants for Everything (nothing extra gets blocked); "Block" variants for a list or schedule.
            var suffix = SelectedTarget?.Kind == LockTargetKind.Everything ? "Edit" : "Block";
            var key = Kind switch
            {
                WizardLockKind.Timer => "Wiz.SumTimer",
                WizardLockKind.Restart => "Wiz.SumRestart",
                WizardLockKind.RandomText when RandomTextAlsoTimed => "Wiz.SumRandomTimed",
                _ => "Wiz.SumRandom",
            };
            return L.F(key + suffix, target, L.Words(Duration), RandomTextLength);
        }
    }

    public string AcknowledgeText => L.T(Kind == WizardLockKind.RandomText ? "Wiz.AckRandom" : "Wiz.Ack");

    public string ResultSummary { get; private set; } = "";

    /// <summary>Raised when the lock was created; the window closes with DialogResult = true.</summary>
    public event EventHandler? Completed;

    private bool CanNext() => !IsBusy && Step switch
    {
        LockWizardFlow.TargetStep => SelectedTarget is not null,
        LockWizardFlow.KindStep => true,
        LockWizardFlow.DetailsStep => !ShowsDuration || (Duration >= TimeSpan.FromMinutes(1) && Duration <= TimeSpan.FromDays(365)),
        LockWizardFlow.ReviewStep => Acknowledged,
        _ => false,
    };

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        Error = "";
        if (!IsReviewStep)
        {
            var next = LockWizardFlow.Next(Step, KindPreselected);
            if (next == LockWizardFlow.ReviewStep) Acknowledged = false;
            Step = next;
            return;
        }
        await CreateAsync();
    }

    private bool CanBack() => Step > LockWizardFlow.TargetStep && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanBack))]
    private void Back()
    {
        Error = "";
        Step = LockWizardFlow.Previous(Step, KindPreselected);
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
            Error = L.T("Wiz.ErrUnavailable");
        }
        catch (ServiceRequestException ex)
        {
            Error = ServiceErrors.Describe(ex);
        }
        finally
        {
            IsBusy = false;
            NextCommand.NotifyCanExecuteChanged();
        }
    }
}
