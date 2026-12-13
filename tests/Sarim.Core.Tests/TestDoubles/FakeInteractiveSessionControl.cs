using Sarim.Service.Infrastructure;

namespace Sarim.Core.Tests.TestDoubles;

public sealed class FakeInteractiveSessionControl : IInteractiveSessionControl
{
    public List<int> ActiveSessions { get; } = [];
    public List<int> Disconnected { get; } = [];
    public HashSet<int> FailDisconnect { get; } = [];
    public int EnumerateCalls { get; private set; }

    public IReadOnlyList<int> GetActiveInteractiveSessionIds()
    {
        EnumerateCalls++;
        return ActiveSessions.ToList();
    }

    public bool Disconnect(int sessionId)
    {
        if (FailDisconnect.Contains(sessionId)) return false;
        Disconnected.Add(sessionId);
        ActiveSessions.Remove(sessionId);
        return true;
    }
}
