using System.Runtime.InteropServices;
using Sarim.Core.Enforcement;
using Sarim.Core.Models;
using Microsoft.Win32;

namespace Sarim.UI.Services;

/// <summary>
/// Fast UX layer for a Workstation Lock: while one is enforcing, the desktop app locks the workstation
/// once, then again every time the user signs back in. It is not the enforcement boundary: the session 0
/// service independently disconnects interactive sessions (WorkstationLockEnforcer, WTSDisconnectSession),
/// so killing or suspending Sarim.UI.exe can't bypass the lock. Gated twice (CLAUDE.md §4): the service must report strict enforcement allowed,
/// and this process's own guard must agree (never in DEBUG builds or with DEV_BYPASS.flag).
/// </summary>
public sealed partial class WorkstationSessionLocker : IDisposable
{
    private readonly StatusMonitor _monitor;
    private readonly ISystemEnvironmentGuard _guard;
    private bool _active;

    public WorkstationSessionLocker(StatusMonitor monitor, ISystemEnvironmentGuard guard)
    {
        _monitor = monitor;
        _guard = guard;
        _monitor.Updated += OnStatusUpdated;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    /// <summary>A Workstation Lock is enforcing (whether or not this build may actually lock the PC).</summary>
    public bool IsWorkstationLockActive => _monitor.Status?.Locks.Any(l => l.Type == LockType.WorkstationLock && l.IsEnforcing) == true;

    /// <summary>True when this process is allowed to lock the workstation.</summary>
    public bool CanLockWorkstation => _monitor.Status?.StrictEnforcementAllowed == true && _guard.IsStrictEnforcementAllowed();

    private void OnStatusUpdated(object? sender, EventArgs e)
    {
        var shouldBeActive = IsWorkstationLockActive && CanLockWorkstation;
        if (shouldBeActive && !_active)
            LockWorkStation();
        _active = shouldBeActive;
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (_active && e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon && CanLockWorkstation)
            LockWorkStation();
    }

    public void Dispose()
    {
        _monitor.Updated -= OnStatusUpdated;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LockWorkStation();
}
