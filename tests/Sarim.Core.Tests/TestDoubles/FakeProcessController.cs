using Sarim.Core.Enforcement;
using Sarim.Service.Infrastructure;

namespace Sarim.Core.Tests.TestDoubles;

public sealed class FakeProcessController : IProcessController
{
    public List<ProcessInfo> Running { get; } = [];
    public List<int> Killed { get; } = [];
    public bool FailKills { get; set; }
    public int ListCalls { get; private set; }

    /// <summary>What the process behind an id looks like when the kill handle is opened (simulates PID reuse).</summary>
    public Dictionary<int, ProcessInfo> IdentityAtKill { get; } = [];

    public IReadOnlyList<ProcessInfo> GetProcesses()
    {
        ListCalls++;
        return Running.ToList();
    }

    public bool TryKill(int processId, Func<ProcessInfo, bool> verify)
    {
        if (FailKills) return false;
        var current = IdentityAtKill.GetValueOrDefault(processId) ?? Running.FirstOrDefault(p => p.Id == processId);
        if (current is null || !verify(current)) return false;
        Killed.Add(processId);
        Running.RemoveAll(p => p.Id == processId);
        return true;
    }
}
