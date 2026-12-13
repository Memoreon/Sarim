using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.Core.Scheduling;
using Sarim.UI.Services;

namespace Sarim.UI.ViewModels;

public sealed partial class ScheduleItem(Schedule schedule, string listName) : ObservableObject
{
    public Schedule Schedule { get; } = schedule;
    public long Id => Schedule.Id;
    public string Name => Schedule.Name;

    public string Summary
    {
        get
        {
            var text = L.F("Sched.Summary", L.Name(listName), SchedulesViewModel.HoursText(Schedule.Windows.Sum(w => w.Duration.TotalHours)));
            return Schedule.Enabled ? text : L.F("Sched.Paused", text);
        }
    }

    /// <summary>Re-reads <see cref="Summary"/> after a language switch.</summary>
    public void RefreshText() => OnPropertyChanged(nameof(Summary));

    [ObservableProperty] public partial bool IsLocked { get; set; }
}

public sealed partial class SchedulesViewModel : ObservableObject
{
    private readonly AppServices _app;

    public SchedulesViewModel(AppServices app)
    {
        _app = app;
        _app.Data.Changed += (_, _) => Rebuild();
        _app.Monitor.Updated += (_, _) => UpdateLockState();
        LocalizationService.Instance.LanguageChanged += (_, _) =>
        {
            // Relabel in place: an unsaved schedule being edited keeps its name, list and painted hours.
            foreach (var item in Schedules) item.RefreshText();
            GridEdited();
            OnPropertyChanged(nameof(EditorTitle));
            UpdateLockState();
        };
    }

    /// <summary>"40 ساعة" / "40 hours"; fractional totals keep one decimal.</summary>
    internal static string HoursText(double hours) =>
        hours == Math.Floor(hours) ? L.Plural("Sched.HoursCount", (long)hours) : L.F("Sched.HoursFraction", hours);

    /// <summary>The working week for the "add weekdays" shortcut: Sunday–Thursday in Arabic (Saudi), Monday–Friday in English.</summary>
    private static (DayOfWeek From, DayOfWeek To) Workweek =>
        L.IsArabic ? (DayOfWeek.Sunday, DayOfWeek.Thursday) : (DayOfWeek.Monday, DayOfWeek.Friday);

    public ObservableCollection<ScheduleItem> Schedules { get; } = [];
    public ObservableCollection<BlockList> BlockLists => _app.Data.BlockLists;

    [ObservableProperty] public partial ScheduleItem? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditorTitle), nameof(HasEditor))]
    public partial bool IsEditingNew { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string EditName { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial BlockList? EditBlockList { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool EditEnabled { get; set; } = true;

    /// <summary>The painter edits this grid in place and calls <see cref="GridEdited"/>.</summary>
    [ObservableProperty] public partial WeekSlotGrid Grid { get; private set; } = new();

    [ObservableProperty] public partial string WeeklyHoursText { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DeleteCommand), nameof(ClearCommand), nameof(FillWorkdaysCommand))]
    public partial bool IsEditorEditable { get; private set; }

    [ObservableProperty] public partial string LockNotice { get; private set; } = "";
    [ObservableProperty] public partial bool IsConnected { get; private set; }

    public bool HasEditor => Selected is not null || IsEditingNew;

    /// <summary>The schedule list pane is shown only once a schedule exists, so an empty page has no dead column.</summary>
    public bool HasSchedules => Schedules.Count > 0;

    /// <summary>A schedule switches a blocklist, so "New schedule" waits until one exists.</summary>
    public bool HasBlockLists => BlockLists.Count > 0;
    public string EditorTitle => IsEditingNew ? L.T("Sched.New") : Selected?.Name ?? "";

    partial void OnSelectedChanged(ScheduleItem? value)
    {
        if (value is not null)
        {
            IsEditingNew = false;
            LoadEditor(value.Schedule);
        }
        OnPropertyChanged(nameof(HasEditor));
        OnPropertyChanged(nameof(EditorTitle));
        UpdateLockState();
    }

    private void LoadEditor(Schedule schedule)
    {
        EditName = schedule.Name;
        EditBlockList = BlockLists.FirstOrDefault(l => l.Id == schedule.BlockListId);
        EditEnabled = schedule.Enabled;
        Grid = WeekSlotGrid.FromWindows(schedule.Windows);
        GridEdited();
    }

    public void GridEdited()
    {
        var hours = Grid.ToWindows().Sum(w => w.Duration.TotalHours);
        WeeklyHoursText = hours == 0 ? L.T("Sched.WeeklyNone") : L.F("Sched.Weekly", HoursText(hours));
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void Rebuild()
    {
        var selectedId = Selected?.Id;
        Schedules.Clear();
        foreach (var s in _app.Data.Schedules)
            Schedules.Add(new ScheduleItem(s, _app.Data.BlockListName(s.BlockListId)));
        OnPropertyChanged(nameof(HasSchedules));
        OnPropertyChanged(nameof(HasBlockLists));

        if (!IsEditingNew)
            Selected = Schedules.FirstOrDefault(s => s.Id == selectedId) ?? Schedules.FirstOrDefault();
        UpdateLockState();
    }

    private void UpdateLockState()
    {
        var status = _app.Monitor.Status;
        IsConnected = status is not null;
        foreach (var s in Schedules) s.IsLocked = status is not null && !status.IsBlockListEditable(s.Schedule.BlockListId);

        // New schedules only add blocking, so they're always allowed; existing ones follow their blocklist's lock.
        IsEditorEditable = IsConnected && (IsEditingNew || (Selected is not null && status.IsBlockListEditable(Selected.Schedule.BlockListId)));
        LockNotice = IsConnected && Selected is not null && !IsEditingNew && !IsEditorEditable
            ? L.F("Sched.LockNotice", L.Name(_app.Data.BlockListName(Selected.Schedule.BlockListId)))
            : "";
        NewScheduleCommand.NotifyCanExecuteChanged();
    }

    private bool CanCreateSchedule() => IsConnected && HasBlockLists;

    [RelayCommand(CanExecute = nameof(CanCreateSchedule))]
    private void NewSchedule()
    {
        Selected = null;
        IsEditingNew = true;
        EditName = L.T("Sched.DefaultName");
        EditBlockList = BlockLists.FirstOrDefault();
        EditEnabled = true;
        Grid = new WeekSlotGrid();
        Grid.Fill(Workweek.From, Workweek.To, 18, 33, true); // 9:00–17:00 on working days to start from
        GridEdited();
        OnPropertyChanged(nameof(HasEditor));
        UpdateLockState();
    }

    private bool CanSave() => IsEditorEditable && EditName.Trim().Length > 0 && EditBlockList is not null && !Grid.IsEmpty;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var schedule = new Schedule
        {
            Id = IsEditingNew ? 0 : Selected?.Id ?? 0,
            Name = EditName.Trim(),
            BlockListId = EditBlockList!.Id,
            Enabled = EditEnabled,
            Windows = Grid.ToWindows(),
        };

        Schedule? saved = null;
        if (!await _app.Feedback.TryAsync(async () => saved = await _app.Client.SaveScheduleAsync(schedule), L.T("Sched.Saved")))
            return;

        IsEditingNew = false;
        await _app.RefreshAllAsync();
        Selected = Schedules.FirstOrDefault(s => s.Id == saved?.Id) ?? Selected;
    }

    private bool CanDelete() => IsEditorEditable && !IsEditingNew && Selected is not null;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        if (Selected is not { } item) return;
        if (!await _app.Feedback.ConfirmDestructiveAsync(L.F("Sched.DeleteTitle", L.Name(item.Name)), L.T("Sched.DeleteBody"), L.T("Sched.DeleteConfirm")))
            return;

        if (await _app.Feedback.TryAsync(() => _app.Client.DeleteScheduleAsync(item.Id), L.F("Sched.Deleted", L.Name(item.Name))))
        {
            Selected = null;
            await _app.RefreshAllAsync();
        }
    }

    [RelayCommand]
    private void CancelNew()
    {
        IsEditingNew = false;
        Selected = Schedules.FirstOrDefault();
        OnPropertyChanged(nameof(HasEditor));
        UpdateLockState();
    }

    [RelayCommand(CanExecute = nameof(IsEditorEditable))]
    private void Clear()
    {
        Grid = new WeekSlotGrid(); // a new instance so the painter redraws
        GridEdited();
    }

    [RelayCommand(CanExecute = nameof(IsEditorEditable))]
    private void FillWorkdays()
    {
        var grid = Grid.Clone();
        grid.Fill(Workweek.From, Workweek.To, 18, 33, true);
        Grid = grid;
        GridEdited();
    }
}
