using FocusGuard.Core.Tests.TestDoubles;
using FocusGuard.Core.Watchdog;
using FocusGuard.Guardian;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusGuard.Core.Tests.Guardian;

public class GuardianMonitorTests
{
    private readonly FakeServiceControl _service = new();
    private readonly FakeGuard _guard = new();

    private GuardianMonitor NewMonitor() => new(_service, _guard, NullLogger<GuardianMonitor>.Instance);

    [Fact]
    public void Running_service_is_left_alone()
    {
        _service.State = ServiceState.Running;

        Assert.Equal(GuardianAction.None, NewMonitor().Check());
        Assert.Equal(0, _service.StartCalls);
    }

    [Fact]
    public void Stopped_service_is_restarted_when_strict_enforcement_is_allowed()
    {
        _service.State = ServiceState.Stopped;

        Assert.Equal(GuardianAction.Restarted, NewMonitor().Check());
        Assert.Equal(1, _service.StartCalls);
    }

    [Fact]
    public void Stopped_service_is_not_respawned_in_debug_or_dev_bypass()
    {
        _service.State = ServiceState.Stopped;
        _guard.Strict = false;

        Assert.Equal(GuardianAction.RestartSuppressed, NewMonitor().Check());
        Assert.Equal(0, _service.StartCalls);
    }

    [Fact]
    public void Missing_service_is_not_treated_as_tampering()
    {
        _service.State = ServiceState.NotInstalled;

        Assert.Equal(GuardianAction.None, NewMonitor().Check());
    }

    [Fact]
    public void Start_failure_is_reported_without_throwing()
    {
        _service.State = ServiceState.Stopped;
        _service.FailStart = true;

        Assert.Equal(GuardianAction.RestartFailed, NewMonitor().Check());
    }

    [Fact]
    public void Disabled_service_means_controlled_maintenance_and_is_not_respawned()
    {
        _service.State = ServiceState.Disabled;

        Assert.Equal(GuardianAction.None, NewMonitor().Check());
        Assert.Equal(0, _service.StartCalls);
    }

    [Fact]
    public void Service_query_failure_is_survived()
    {
        _service.FailQuery = true;

        Assert.Equal(GuardianAction.None, NewMonitor().Check());
    }

    private sealed class FakeServiceControl : IServiceControl
    {
        public ServiceState State { get; set; } = ServiceState.Running;
        public bool FailStart { get; set; }
        public int StartCalls { get; private set; }

        public bool FailQuery { get; set; }

        public ServiceState GetState() => FailQuery ? throw new System.ComponentModel.Win32Exception(5) : State;

        public void Start()
        {
            StartCalls++;
            if (FailStart) throw new InvalidOperationException("access denied");
        }
    }
}
