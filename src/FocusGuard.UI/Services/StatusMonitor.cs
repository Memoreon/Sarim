using CommunityToolkit.Mvvm.ComponentModel;
using FocusGuard.Core.Ipc;

namespace FocusGuard.UI.Services;

/// <summary>
/// Polls <c>status.get</c> once a second on the UI thread's context. <see cref="Status"/> is null while the
/// service is unreachable, which every page treats as "read-only".
/// </summary>
public sealed partial class StatusMonitor(ServiceClient client) : ObservableObject
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private readonly SemaphoreSlim _gate = new(1, 1);

    [ObservableProperty] public partial ServiceStatus? Status { get; private set; }
    [ObservableProperty] public partial bool IsConnected { get; private set; }

    /// <summary>False until the first poll finishes, so the UI doesn't flash "offline" at startup.</summary>
    [ObservableProperty] public partial bool HasPolled { get; private set; }

    /// <summary>Raised after every poll, connected or not.</summary>
    public event EventHandler? Updated;

    /// <summary>Raised when the service goes from unreachable to reachable (including the first success).</summary>
    public event EventHandler? Reconnected;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await RefreshAsync(cancellationToken);
        }
        while (await timer.WaitForNextTickAsync(cancellationToken));
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
            return; // a poll is already in flight

        try
        {
            ServiceStatus? status;
            try
            {
                status = await client.GetStatusAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is ServiceUnavailableException or ServiceRequestException)
            {
                status = null;
            }

            var wasConnected = IsConnected;
            Status = status;
            IsConnected = status is not null;
            HasPolled = true;

            if (IsConnected && !wasConnected)
                Reconnected?.Invoke(this, EventArgs.Empty);
            Updated?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _gate.Release();
        }
    }
}
