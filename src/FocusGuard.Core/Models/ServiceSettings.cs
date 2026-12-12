namespace FocusGuard.Core.Models;

/// <summary>Machine-wide settings owned by FocusGuard.Service and edited from the desktop app.</summary>
public sealed record ServiceSettings
{
    /// <summary>
    /// Turn off DNS-over-HTTPS and the built-in DNS client in Chrome/Edge/Brave while a web block is active,
    /// so browsers resolve through the hosts file. Turning this off is refused while a lock is enforcing.
    /// </summary>
    public bool DohEnforcementEnabled { get; init; } = true;
}
