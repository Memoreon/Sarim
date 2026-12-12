namespace FocusGuard.Core.Models;

/// <summary>Machine-wide settings owned by FocusGuard.Service and edited from the desktop app.</summary>
public sealed record ServiceSettings
{
    /// <summary>
    /// Turn off DNS-over-HTTPS and the built-in DNS client in Chrome/Edge/Brave while a web block is active,
    /// so browsers resolve through the hosts file. Turning this off is refused while a lock is enforcing.
    /// </summary>
    public bool DohEnforcementEnabled { get; init; } = true;

    /// <summary>
    /// Disable Task Manager (<c>DisableTaskMgr = 1</c> in every signed-in user's policy hive) while a lock is enforcing.
    /// Strict enforcement only: never applied in DEBUG builds or while DEV_BYPASS.flag exists. Off by default;
    /// turning it off is refused while a lock is enforcing.
    /// </summary>
    public bool TaskManagerLockEnabled { get; init; }

    /// <summary>True when <paramref name="next"/> switches off any protection that is on in this instance.</summary>
    public bool IsLoosenedBy(ServiceSettings next) =>
        (DohEnforcementEnabled && !next.DohEnforcementEnabled) ||
        (TaskManagerLockEnabled && !next.TaskManagerLockEnabled);
}
