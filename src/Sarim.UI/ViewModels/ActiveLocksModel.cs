using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.UI.Services;
using Wpf.Ui.Controls;

namespace Sarim.UI.ViewModels;

/// <summary>One active lock as shown on the dashboard and the Strict locks page. Updated in place every poll.</summary>
public sealed partial class LockItemViewModel(long id) : ObservableObject
{
    public long Id { get; } = id;

    [ObservableProperty] public partial LockType Type { get; private set; }
    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string Countdown { get; private set; } = "";
    [ObservableProperty] public partial string Detail { get; private set; } = "";
    [ObservableProperty] public partial bool IsEnforcing { get; private set; }
    [ObservableProperty] public partial bool CanUnlockWithText { get; private set; }
    [ObservableProperty] public partial SymbolRegular Icon { get; private set; }

    /// <summary>Only locks that aren't enforcing right now (a schedule lock between windows) can be removed.</summary>
    public bool CanRemove => !IsEnforcing;

    public double? RemainingSeconds { get; private set; }

    internal void Update(LockSummary summary, DataStore data)
    {
        Type = summary.Type;
        IsEnforcing = summary.IsEnforcing;
        CanUnlockWithText = summary.CanUnlockWithText;
        RemainingSeconds = summary.RemainingSeconds;
        OnPropertyChanged(nameof(CanRemove));

        var target = summary.Type == LockType.WorkstationLock ? L.T("Lock.WholePc") : L.Name(data.BlockListName(summary.BlockListId));
        (Title, Icon) = summary.Type switch
        {
            LockType.Timer => (L.F("Lock.TitleTimer", target), SymbolRegular.Timer24),
            LockType.RandomText => (L.F("Lock.TitleRandom", target), SymbolRegular.Keyboard24),
            LockType.Restart => (L.F("Lock.TitleRestart", target), SymbolRegular.ArrowClockwise24),
            LockType.Schedule => (L.F("Lock.TitleSchedule", L.Name(data.ScheduleName(summary.ScheduleId))), SymbolRegular.CalendarLtr24),
            LockType.WorkstationLock => (L.T("Lock.TitleWorkstation"), SymbolRegular.WeatherSnowflake24),
            _ => (target, SymbolRegular.LockClosed24),
        };

        Countdown = summary.RemainingSeconds is { } secs ? L.Clock(TimeSpan.FromSeconds(secs)) : "";
        Detail = (summary.Type, summary.IsEnforcing, summary.RemainingSeconds) switch
        {
            (LockType.Schedule, false, _) => L.T("Lock.DetailScheduleWaiting"),
            (LockType.Schedule, true, { } s) => L.F("Lock.DetailScheduleActive", L.Words(TimeSpan.FromSeconds(s))),
            (LockType.Restart, _, _) => L.T("Lock.DetailRestart"),
            (LockType.RandomText, _, null) => L.T("Lock.DetailRandomOpen"),
            (LockType.RandomText, _, { } s) => L.F("Lock.DetailRandomTimed", L.Words(TimeSpan.FromSeconds(s))),
            (_, _, { } s) => L.F("Lock.DetailEndsIn", L.Words(TimeSpan.FromSeconds(s))),
            _ => "",
        };
    }
}

/// <summary>Keeps one shared, in-place-updated list of active locks in sync with the status poll.</summary>
public sealed class ActiveLocksModel
{
    private readonly DataStore _data;

    public ActiveLocksModel(StatusMonitor monitor, DataStore data)
    {
        _data = data;
        monitor.Updated += (_, _) => Sync(monitor.Status);
        data.Changed += (_, _) => Sync(monitor.Status);
        LocalizationService.Instance.LanguageChanged += (_, _) => Sync(monitor.Status);
    }

    public ObservableCollection<LockItemViewModel> Items { get; } = [];

    private void Sync(ServiceStatus? status)
    {
        var active = status?.Locks.Where(l => l.Status == LockStatus.Active)
                         .OrderByDescending(l => l.IsEnforcing)
                         .ThenByDescending(l => l.RemainingSeconds ?? double.MaxValue)
                         .ToList() ?? [];

        for (var i = Items.Count - 1; i >= 0; i--)
            if (active.All(l => l.Id != Items[i].Id))
                Items.RemoveAt(i);

        for (var i = 0; i < active.Count; i++)
        {
            var existing = Items.FirstOrDefault(x => x.Id == active[i].Id);
            if (existing is null)
            {
                existing = new LockItemViewModel(active[i].Id);
                Items.Insert(Math.Min(i, Items.Count), existing);
            }
            else if (Items.IndexOf(existing) != i)
            {
                Items.Move(Items.IndexOf(existing), i);
            }
            existing.Update(active[i], _data);
        }
    }
}
