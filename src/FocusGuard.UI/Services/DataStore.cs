using System.Collections.ObjectModel;
using FocusGuard.Core.Models;

namespace FocusGuard.UI.Services;

/// <summary>Blocklists and schedules as last read from the service. Pages reload it after every change.</summary>
public sealed class DataStore(ServiceClient client)
{
    public ObservableCollection<BlockList> BlockLists { get; } = [];
    public ObservableCollection<Schedule> Schedules { get; } = [];

    /// <summary>Raised on the UI thread after a successful reload.</summary>
    public event EventHandler? Changed;

    public async Task ReloadAsync()
    {
        var lists = await client.GetBlockListsAsync();
        var schedules = await client.GetSchedulesAsync();

        Replace(BlockLists, lists.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase));
        Replace(Schedules, schedules.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public string BlockListName(long? id) =>
        id is { } v ? BlockLists.FirstOrDefault(l => l.Id == v)?.Name ?? L.F("Data.BlocklistN", v) : L.T("Data.Everything");

    public string ScheduleName(long? id) =>
        id is { } v ? Schedules.FirstOrDefault(s => s.Id == v)?.Name ?? L.F("Data.ScheduleN", v) : "";

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }
}
