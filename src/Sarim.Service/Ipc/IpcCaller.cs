using System.Runtime.InteropServices;

namespace Sarim.Service.Ipc;

/// <summary>Who sent an IPC request: the client process id read from the pipe handle, when it could be read.</summary>
public sealed record IpcCaller(int? ProcessId)
{
    /// <summary>A caller whose process could not be identified.</summary>
    public static readonly IpcCaller Unknown = new((int?)null);
}

/// <summary>
/// Decides whether an IPC caller may create locks. Lock creation changes the whole machine (process kills,
/// workstation lock), so when the service runs as LocalSystem only a process in the active interactive console
/// session may ask for one: not a background session, another user's disconnected session, or session 0.
/// </summary>
public interface IInteractiveSessionValidator
{
    bool IsInteractiveConsoleCaller(IpcCaller caller);
}

/// <summary>
/// Compares the caller's session (<c>ProcessIdToSessionId</c>) with <c>WTSGetActiveConsoleSessionId</c>.
/// Not enforced when the service runs as a plain console process (development) or when strict enforcement
/// is off (DEBUG build or <c>DEV_BYPASS.flag</c>), so local development keeps working.
/// </summary>
public sealed partial class ConsoleSessionValidator(bool enforce) : IInteractiveSessionValidator
{
    private const uint NoConsoleSession = 0xFFFFFFFF;

    public bool Enforced => enforce;

    public bool IsInteractiveConsoleCaller(IpcCaller caller)
    {
        if (!enforce)
            return true;
        if (caller.ProcessId is not { } pid || pid <= 0)
            return false;
        if (!ProcessIdToSessionId((uint)pid, out var callerSession))
            return false;

        var console = WTSGetActiveConsoleSessionId();
        return console != NoConsoleSession && callerSession == console;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ProcessIdToSessionId(uint processId, out uint sessionId);

    [LibraryImport("kernel32.dll")]
    private static partial uint WTSGetActiveConsoleSessionId();
}
