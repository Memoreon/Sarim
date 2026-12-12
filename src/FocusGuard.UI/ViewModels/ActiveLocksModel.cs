using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;
using FocusGuard.UI.Services;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.ViewModels;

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

        var target = summary.Type == LockType.FrozenTurkey ? "the whole PC" : data.BlockListName(summary.BlockListId);
        (Title, Icon) = summary.Type switch
        {
            LockType.Timer => ($"{target}, timer lock", SymbolRegular.Timer24),
            LockType.RandomText => ($"{target}, random-text lock", SymbolRegular.Keyboard24),
            LockType.Restart => ($"{target}, locked until restart", SymbolRegular.ArrowClockwise24),
            LockType.Schedule => ($"{data.ScheduleName(summary.ScheduleId)}, schedule lock", SymbolRegular.CalendarLtr24),
            LockType.FrozenTurkey => ("Frozen Turkey: the whole PC", SymbolRegular.WeatherSnowflake24),
            _ => (target, SymbolRegular.LockClosed24),
        };

        Countdown = summary.RemainingSeconds is { } secs ? DurationText.Clock(TimeSpan.FromSeconds(secs)) : "";
        Detail = (summary.Type, summary.IsEnforcing, summary.RemainingSeconds) switch
        {
            (LockType.Schedule, false, _) => "Waiting for the next scheduled block. You can remove it until then.",
            (LockType.Schedule, true, { } s) => $"Protected for this scheduled block, {DurationText.Words(TimeSpan.FromSeconds(s))} left.",
            (LockType.Restart, _, _) => "Ends the next time Windows restarts.",
            (LockType.RandomText, _, null) => "Stays on until you type the unlock text.",
            (LockType.RandomText, _, { } s) => $"Ends in {DurationText.Words(TimeSpan.FromSeconds(s))}, or earlier by typing the unlock text.",
            (_, _, { } s) => $"Ends in {DurationText.Words(TimeSpan.FromSeconds(s))}.",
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
