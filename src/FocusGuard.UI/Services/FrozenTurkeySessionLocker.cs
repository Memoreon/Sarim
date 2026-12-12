using System.Runtime.InteropServices;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Models;
using Microsoft.Win32;

namespace FocusGuard.UI.Services;

/// <summary>
/// The service runs in session 0 and can't lock the interactive desktop, so the desktop app does it:
/// while a Frozen Turkey lock is enforcing it locks the workstation once, then again every time the
/// user signs back in. Gated twice (CLAUDE.md §4): the service must report strict enforcement allowed,
/// and this process's own guard must agree (never in DEBUG builds or with DEV_BYPASS.flag).
/// </summary>
public sealed partial class FrozenTurkeySessionLocker : IDisposable
{
    private readonly StatusMonitor _monitor;
    private readonly ISystemEnvironmentGuard _guard;
    private bool _active;

    public FrozenTurkeySessionLocker(StatusMonitor monitor, ISystemEnvironmentGuard guard)
    {
        _monitor = monitor;
        _guard = guard;
        _monitor.Updated += OnStatusUpdated;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    /// <summary>A Frozen Turkey lock is enforcing (whether or not this build may actually lock the PC).</summary>
    public bool IsFrozenTurkeyActive => _monitor.Status?.Locks.Any(l => l.Type == LockType.FrozenTurkey && l.IsEnforcing) == true;

    /// <summary>True when this process is allowed to lock the workstation.</summary>
    public bool CanLockWorkstation => _monitor.Status?.StrictEnforcementAllowed == true && _guard.IsStrictEnforcementAllowed();

    private void OnStatusUpdated(object? sender, EventArgs e)
    {
        var shouldBeActive = IsFrozenTurkeyActive && CanLockWorkstation;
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
