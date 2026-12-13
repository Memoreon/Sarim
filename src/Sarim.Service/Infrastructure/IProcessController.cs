using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarim.Core.Enforcement;
using Microsoft.Win32.SafeHandles;

namespace Sarim.Service.Infrastructure;

public interface IProcessController
{
    IReadOnlyList<ProcessInfo> GetProcesses();

    /// <summary>
    /// Terminates <paramref name="processId"/> only if the process behind that id <em>right now</em> still
    /// passes <paramref name="verify"/>. The identity handed to <paramref name="verify"/> is read from the
    /// same handle that is then terminated, so a PID reused between enumeration and kill is never hit.
    /// </summary>
    bool TryKill(int processId, Func<ProcessInfo, bool> verify);
}

/// <summary>Thin seam over the Win32 process APIs so the verify-then-terminate flow is unit-testable.</summary>
public interface INativeProcessApi
{
    /// <summary>Opens the process; returns an invalid handle on failure.</summary>
    SafeProcessHandle Open(int processId, uint desiredAccess);

    /// <summary>Full image path of the process behind <paramref name="handle"/>, or null.</summary>
    string? QueryImagePath(SafeProcessHandle handle);

    bool Terminate(SafeProcessHandle handle, uint exitCode);
}

public sealed class WindowsProcessController(INativeProcessApi native) : IProcessController
{
    public const uint ProcessTerminate = 0x0001;
    public const uint ProcessQueryLimitedInformation = 0x1000;
    public const uint TerminatedExitCode = 1;

    public IReadOnlyList<ProcessInfo> GetProcesses()
    {
        var result = new List<ProcessInfo>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    result.Add(new ProcessInfo(process.Id, process.ProcessName + ".exe", TryGetImagePath(process.Id)));
                }
                catch (InvalidOperationException)
                {
                    // exited while enumerating
                }
            }
        }
        return result;
    }

    /// <summary>
    /// SEC-009: one handle with QUERY_LIMITED_INFORMATION | TERMINATE is opened, the image path is read
    /// from that exact handle, re-checked against the protected list and the caller's rule, and the same
    /// handle is terminated. An open handle pins the process object, so its id cannot be reused meanwhile.
    /// Fails closed: if the image path can't be read the process is left alone.
    /// </summary>
    public bool TryKill(int processId, Func<ProcessInfo, bool> verify)
    {
        using var handle = native.Open(processId, ProcessQueryLimitedInformation | ProcessTerminate);
        if (handle.IsInvalid)
            return false;

        var path = native.QueryImagePath(handle);
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var identity = new ProcessInfo(processId, Path.GetFileName(path), path.ToLowerInvariant());
        if (ProcessMatcher.IsProtected(identity.Name) || !verify(identity))
            return false;

        return native.Terminate(handle, TerminatedExitCode);
    }

    /// <summary>
    /// QueryFullProcessImageName works with the limited-information right, so it succeeds for most
    /// processes (including elevated ones when running as LocalSystem) where Process.MainModule throws.
    /// </summary>
    private string? TryGetImagePath(int processId)
    {
        using var handle = native.Open(processId, ProcessQueryLimitedInformation);
        return handle.IsInvalid ? null : native.QueryImagePath(handle)?.ToLowerInvariant();
    }
}

public sealed partial class Win32ProcessApi : INativeProcessApi
{
    public SafeProcessHandle Open(int processId, uint desiredAccess) => OpenProcess(desiredAccess, false, (uint)processId);

    public string? QueryImagePath(SafeProcessHandle handle)
    {
        Span<char> buffer = stackalloc char[1024];
        var size = (uint)buffer.Length;
        unsafe
        {
            fixed (char* p = buffer)
            {
                return QueryFullProcessImageName(handle, 0, p, ref size) ? new string(p, 0, (int)size) : null;
            }
        }
    }

    public bool Terminate(SafeProcessHandle handle, uint exitCode) => TerminateProcess(handle, exitCode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* exeName, ref uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(SafeProcessHandle process, uint exitCode);
}
