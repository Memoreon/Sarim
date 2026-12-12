using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;
using FocusGuard.Core.Scheduling;
using FocusGuard.UI.Services;

namespace FocusGuard.UI.ViewModels;

public sealed partial class ScheduleItem(Schedule schedule, string listName) : ObservableObject
{
    public Schedule Schedule { get; } = schedule;
    public long Id => Schedule.Id;
    public string Name => Schedule.Name;

    public string Summary
    {
        get
        {
            var hours = Schedule.Windows.Sum(w => w.Duration.TotalHours);
            var text = $"Blocks {listName}, {hours:0.#} {(hours == 1 ? "hour" : "hours")} a week";
            return Schedule.Enabled ? text : text + ", paused";
        }
    }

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
    }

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
    public string EditorTitle => IsEditingNew ? "New schedule" : Selected?.Name ?? "";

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
        WeeklyHoursText = hours == 0 ? "No time painted yet" : $"{hours:0.#} {(hours == 1 ? "hour" : "hours")} a week";
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void Rebuild()
    {
        var selectedId = Selected?.Id;
        Schedules.Clear();
        foreach (var s in _app.Data.Schedules)
            Schedules.Add(new ScheduleItem(s, _app.Data.BlockListName(s.BlockListId)));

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
            ? $"{_app.Data.BlockListName(Selected.Schedule.BlockListId)} is locked, so this schedule can't be changed or deleted until the lock ends."
            : "";
        NewScheduleCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private void NewSchedule()
    {
        Selected = null;
        IsEditingNew = true;
        EditName = "Work hours";
        EditBlockList = BlockLists.FirstOrDefault();
        EditEnabled = true;
        Grid = new WeekSlotGrid();
        Grid.Fill(DayOfWeek.Monday, DayOfWeek.Friday, 18, 33, true); // 9:00–17:00 to start from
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
        if (!await _app.Feedback.TryAsync(async () => saved = await _app.Client.SaveScheduleAsync(schedule), "Schedule saved"))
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
        if (!await _app.Feedback.ConfirmAsync($"Delete {item.Name}?", "The blocklist itself stays. Only this weekly timetable is removed.", "Delete schedule"))
            return;

        if (await _app.Feedback.TryAsync(() => _app.Client.DeleteScheduleAsync(item.Id), $"Deleted {item.Name}"))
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
        grid.Fill(DayOfWeek.Monday, DayOfWeek.Friday, 18, 33, true);
        Grid = grid;
        GridEdited();
    }
}
