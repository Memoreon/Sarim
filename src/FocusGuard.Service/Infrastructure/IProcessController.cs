using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FocusGuard.Core.Enforcement;
using Microsoft.Win32.SafeHandles;

namespace FocusGuard.Service.Infrastructure;

public interface IProcessController
{
    IReadOnlyList<ProcessInfo> GetProcesses();
    bool TryKill(int processId);
}

public sealed partial class WindowsProcessController : IProcessController
{
    private const uint ProcessQueryLimitedInformation = 0x1000;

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

    public bool TryKill(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            process.Kill(entireProcessTree: false);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// QueryFullProcessImageName works with the limited-information right, so it succeeds for most
    /// processes (including elevated ones when running as LocalSystem) where Process.MainModule throws.
    /// </summary>
    private static string? TryGetImagePath(int processId)
    {
        using var handle = OpenProcess(ProcessQueryLimitedInformation, false, (uint)processId);
        if (handle.IsInvalid)
            return null;

        Span<char> buffer = stackalloc char[1024];
        var size = (uint)buffer.Length;
        unsafe
        {
            fixed (char* p = buffer)
            {
                return QueryFullProcessImageName(handle, 0, p, ref size)
                    ? new string(p, 0, (int)size).ToLowerInvariant()
                    : null;
            }
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* exeName, ref uint size);
}
