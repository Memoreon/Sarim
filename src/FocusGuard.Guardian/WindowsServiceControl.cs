using System.ServiceProcess;

namespace FocusGuard.Guardian;

public sealed class WindowsServiceControl(string serviceName) : IServiceControl
{
    public ServiceState GetState()
    {
        try
        {
            using var controller = new ServiceController(serviceName);
            return controller.Status switch
            {
                ServiceControllerStatus.Running => ServiceState.Running,
                ServiceControllerStatus.Stopped => ServiceState.Stopped,
                ServiceControllerStatus.Paused => ServiceState.Paused,
                _ => ServiceState.Pending,
            };
        }
        catch (InvalidOperationException)
        {
            return ServiceState.NotInstalled;
        }
    }

    public void Start()
    {
        using var controller = new ServiceController(serviceName);
        controller.Start();
    }
}
