using FocusGuard.Core.Enforcement;
using FocusGuard.Service.Infrastructure;

namespace FocusGuard.Core.Tests.TestDoubles;

public sealed class FakeProcessController : IProcessController
{
    public List<ProcessInfo> Running { get; } = [];
    public List<int> Killed { get; } = [];
    public bool FailKills { get; set; }
    public int ListCalls { get; private set; }

    public IReadOnlyList<ProcessInfo> GetProcesses()
    {
        ListCalls++;
        return Running.ToList();
    }

    public bool TryKill(int processId)
    {
        if (FailKills) return false;
        Killed.Add(processId);
        Running.RemoveAll(p => p.Id == processId);
        return true;
    }
}
