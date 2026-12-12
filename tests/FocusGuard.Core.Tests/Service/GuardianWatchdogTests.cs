using FocusGuard.Core.Tests.TestDoubles;
using FocusGuard.Core.Watchdog;
using FocusGuard.Service.Enforcement;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusGuard.Core.Tests.Service;

/// <summary>The service side of the mutual watchdog: it keeps FocusGuard.Guardian alive while a lock enforces.</summary>
public class GuardianWatchdogTests
{
    private readonly FakeGuard _guard = new();
    private readonly FakeControl _guardian = new() { State = ServiceState.Stopped };

    private GuardianWatchdog NewWatchdog() => new(_guardian, _guard, NullLogger<GuardianWatchdog>.Instance);

    [Fact]
    public void Stopped_guardian_is_restarted_while_a_lock_enforces()
    {
        Assert.Equal(WatchdogAction.Restarted, NewWatchdog().Check(lockEnforcing: true));
        Assert.Equal(1, _guardian.StartCalls);
    }

    [Fact]
    public void Guardian_is_left_alone_when_no_lock_enforces()
    {
        Assert.Equal(WatchdogAction.NotRequired, NewWatchdog().Check(lockEnforcing: false));
        Assert.Equal(0, _guardian.StartCalls);
    }

    [Fact]
    public void Never_respawns_in_debug_or_dev_bypass()
    {
        _guard.Strict = false;

        Assert.Equal(WatchdogAction.RestartSuppressed, NewWatchdog().Check(lockEnforcing: true));
        Assert.Equal(0, _guardian.StartCalls);
    }

    [Theory]
    [InlineData(ServiceState.Disabled)]
    [InlineData(ServiceState.NotInstalled)]
    [InlineData(ServiceState.Running)]
    [InlineData(ServiceState.Pending)]
    public void Only_a_plain_stopped_guardian_is_restarted(ServiceState state)
    {
        _guardian.State = state;

        Assert.Equal(WatchdogAction.None, NewWatchdog().Check(lockEnforcing: true));
        Assert.Equal(0, _guardian.StartCalls);
    }

    [Fact]
    public void Failures_are_reported_without_throwing()
    {
        _guardian.FailStart = true;
        Assert.Equal(WatchdogAction.RestartFailed, NewWatchdog().Check(lockEnforcing: true));

        _guardian.FailQuery = true;
        Assert.Equal(WatchdogAction.None, NewWatchdog().Check(lockEnforcing: true));
    }

    private sealed class FakeControl : IServiceControl
    {
        public ServiceState State { get; set; }
        public bool FailStart { get; set; }
        public bool FailQuery { get; set; }
        public int StartCalls { get; private set; }

        public ServiceState GetState() => FailQuery ? throw new System.ComponentModel.Win32Exception(5) : State;

        public void Start()
        {
            StartCalls++;
            if (FailStart) throw new InvalidOperationException("cannot start");
        }
    }
}
