using System.ComponentModel;
using System.ServiceProcess;

namespace FocusGuard.Core.Watchdog;

/// <summary>
/// <see cref="Disabled"/> means an administrator set the start type to Disabled (install, upgrade or uninstall in
/// progress): watchdogs treat that as controlled maintenance and never fight it.
/// </summary>
public enum ServiceState { Running, Stopped, Paused, Pending, NotInstalled, Disabled }

public enum WatchdogAction { None, NotRequired, Restarted, RestartSuppressed, RestartFailed }

public interface IServiceControl
{
    ServiceState GetState();
    void Start();
}

/// <summary>Service Control Manager access for the FocusGuard / FocusGuardGuardian pair.</summary>
public sealed class WindowsServiceControl(string serviceName) : IServiceControl
{
    public string ServiceName => serviceName;

    public ServiceState GetState()
    {
        try
        {
            using var controller = new ServiceController(serviceName);
            var status = controller.Status;
            if (status == ServiceControllerStatus.Stopped && controller.StartType == ServiceStartMode.Disabled)
                return ServiceState.Disabled;

            return status switch
            {
                ServiceControllerStatus.Running => ServiceState.Running,
                ServiceControllerStatus.Stopped => ServiceState.Stopped,
                ServiceControllerStatus.Paused => ServiceState.Paused,
                _ => ServiceState.Pending,
            };
        }
        catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: 1060 })
        {
            return ServiceState.NotInstalled; // ERROR_SERVICE_DOES_NOT_EXIST
        }
        catch (InvalidOperationException)
        {
            return ServiceState.Pending; // access denied, marked for deletion, SCM busy: don't act on it
        }
    }

    public void Start()
    {
        using var controller = new ServiceController(serviceName);
        controller.Start();
    }
}
