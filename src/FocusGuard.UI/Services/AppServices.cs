using FocusGuard.UI.ViewModels;

namespace FocusGuard.UI.Services;

/// <summary>Composition root handed to every view model.</summary>
public sealed class AppServices(
    ServiceClient client,
    StatusMonitor monitor,
    DataStore data,
    ActiveLocksModel locks,
    UiSettingsStore uiSettings,
    UiFeedback feedback,
    FrozenTurkeySessionLocker frozenTurkey)
{
    public ServiceClient Client { get; } = client;
    public StatusMonitor Monitor { get; } = monitor;
    public DataStore Data { get; } = data;
    public ActiveLocksModel Locks { get; } = locks;
    public UiSettingsStore UiSettings { get; } = uiSettings;
    public UiFeedback Feedback { get; } = feedback;
    public FrozenTurkeySessionLocker FrozenTurkey { get; } = frozenTurkey;

    /// <summary>Reload blocklists/schedules and status after a change; failures surface on the next poll.</summary>
    public async Task RefreshAllAsync()
    {
        try { await Data.ReloadAsync(); }
        catch (Exception ex) when (ex is ServiceUnavailableException or ServiceRequestException) { }
        await Monitor.RefreshAsync();
    }
}
