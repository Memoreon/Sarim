using System.Runtime.InteropServices;

namespace Sarim.Service.Infrastructure;

/// <summary>Seam over the Remote Desktop Services (WTS) session APIs so enforcement is unit-testable.</summary>
public interface IInteractiveSessionControl
{
    /// <summary>Ids of interactive sessions a user is currently signed in to and connected to (never session 0).</summary>
    IReadOnlyList<int> GetActiveInteractiveSessionIds();

    /// <summary>Disconnects the session (its desktop goes back to the sign-in screen; apps keep running).</summary>
    bool Disconnect(int sessionId);
}

public sealed partial class WtsInteractiveSessionControl : IInteractiveSessionControl
{
    private const int WtsActive = 0;
    private const uint NoConsoleSession = 0xFFFFFFFF;
    private static readonly IntPtr CurrentServer = IntPtr.Zero;

    public IReadOnlyList<int> GetActiveInteractiveSessionIds()
    {
        var ids = new List<int>();
        if (TryEnumerateActiveSessions(ids))
            return ids;

        // Enumeration failed: fall back to the physical console session.
        var console = WTSGetActiveConsoleSessionId();
        if (console != NoConsoleSession && console != 0)
            ids.Add((int)console);
        return ids;
    }

    public bool Disconnect(int sessionId)
    {
#if DEBUG
        // Belt and braces (CLAUDE.md §4): a DEBUG build never disconnects a session, whatever the caller checked.
        _ = sessionId;
        return false;
#else
        return sessionId > 0 && WTSDisconnectSession(CurrentServer, (uint)sessionId, false);
#endif
    }

    private static unsafe bool TryEnumerateActiveSessions(List<int> ids)
    {
        if (!WTSEnumerateSessionsW(CurrentServer, 0, 1, out var buffer, out var count))
            return false;

        try
        {
            var sessions = (WtsSessionInfo*)buffer;
            for (var i = 0; i < count; i++)
            {
                if (sessions[i].SessionId != 0 && sessions[i].State == WtsActive)
                    ids.Add((int)sessions[i].SessionId);
            }
            return true;
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WtsSessionInfo
    {
        public uint SessionId;
        public IntPtr WinStationName;
        public int State;
    }

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSEnumerateSessionsW(IntPtr server, uint reserved, uint version, out IntPtr sessionInfo, out int count);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(IntPtr memory);

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSDisconnectSession(IntPtr server, uint sessionId, [MarshalAs(UnmanagedType.Bool)] bool wait);

    [LibraryImport("kernel32.dll")]
    private static partial uint WTSGetActiveConsoleSessionId();
}
