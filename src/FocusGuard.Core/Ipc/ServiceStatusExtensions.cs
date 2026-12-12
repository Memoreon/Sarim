namespace FocusGuard.Core.Ipc;

/// <summary>Client-side mirror of the service's edit rules, so the UI can disable controls before a request is refused.</summary>
public static class ServiceStatusExtensions
{
    /// <summary>
    /// False while an enforcing lock targets the list or is global — the same rule as
    /// <see cref="Locking.LockEngine.IsBlockListEditable"/>. A null status (service unreachable) is never editable.
    /// </summary>
    public static bool IsBlockListEditable(this ServiceStatus? status, long blockListId) =>
        status is not null &&
        !status.Locks.Any(l => l.IsEnforcing && (l.BlockListId is null || l.BlockListId == blockListId));

    /// <summary>The enforcing lock that ends last; open-ended locks (Restart, untimed Random-Text) count as longest.</summary>
    public static LockSummary? LongestEnforcingLock(this ServiceStatus? status) =>
        status?.Locks.Where(l => l.IsEnforcing)
            .OrderByDescending(l => l.RemainingSeconds ?? double.PositiveInfinity)
            .FirstOrDefault();
}
