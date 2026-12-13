using System.ComponentModel;
using System.Runtime.InteropServices;
using Sarim.Core.Enforcement;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sarim.Service.Infrastructure;

/// <summary>
/// HKEY_USERS access for per-user policies. Only hives that are already loaded (signed-in users) are touched;
/// writing never creates a hive key, so a typo'd or unloaded SID fails instead of littering HKEY_USERS.
/// </summary>
/// <remarks>
/// SEC-001: a user owns their own hive and can turn any key on the policy path into a registry symbolic link
/// (<c>REG_LINK</c> <c>SymbolicLinkValue</c>) pointing elsewhere, so a LocalSystem write would land in a key of the
/// user's choosing. Every access therefore walks the path one segment at a time from <c>HKEY_USERS</c>, opening each
/// key with <c>REG_OPTION_OPEN_LINK</c> (the link key itself, never its target) and aborting with
/// <see cref="RegistrySymbolicLinkException"/> as soon as a segment is a link. Missing segments are created on the
/// verified parent handle, also with <c>REG_OPTION_OPEN_LINK</c>.
/// </remarks>
public sealed partial class WindowsUserHiveRegistry(ILogger<WindowsUserHiveRegistry> logger) : IUserHiveRegistry
{
    private const uint RegOptionOpenLink = 0x00000008;
    private const uint RegLink = 6;
    private const int KeyRead = 0x20019;
    private const int KeyWrite = 0x20006;
    private const int KeyWow6464Key = 0x0100;
    private const int ErrorSuccess = 0;
    private const int ErrorFileNotFound = 2;
    private const int ErrorAccessDenied = 5;
    private const int ErrorMoreData = 234;
    private const string SymbolicLinkValueName = "SymbolicLinkValue";
    private static readonly IntPtr HKeyUsers = new(unchecked((int)0x80000003)); // predefined HKEY, sign-extended on x64

    private static RegistryKey Users() => RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);

    public IReadOnlyList<string> GetLoadedHives()
    {
        using var root = Users();
        return root.GetSubKeyNames();
    }

    public object? GetValue(string sid, string subKey, string valueName)
    {
        using var key = OpenPath(sid, subKey, write: false, create: false);
        return key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public void SetValue(string sid, string subKey, string valueName, object value)
    {
        using var key = OpenPath(sid, subKey, write: true, create: true)!;
        key.SetValue(valueName, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
    }

    public void DeleteValue(string sid, string subKey, string valueName)
    {
        using var key = OpenPath(sid, subKey, write: true, create: false);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    /// <summary>True when <paramref name="key"/> (opened with REG_OPTION_OPEN_LINK) is a registry symbolic link.</summary>
    public static bool IsSymbolicLink(SafeRegistryHandle key)
    {
        uint size = 0;
        var error = RegQueryValueEx(key, SymbolicLinkValueName, IntPtr.Zero, out var type, IntPtr.Zero, ref size);
        return error is ErrorSuccess or ErrorMoreData && type == RegLink;
    }

    /// <summary>
    /// Opens <c>HKEY_USERS\{sid}\{subKey}</c> without following any registry link. Returns null when a segment is
    /// missing and <paramref name="create"/> is false. The hive key itself is never created.
    /// </summary>
    private RegistryKey? OpenPath(string sid, string subKey, bool write, bool create)
    {
        if (string.IsNullOrEmpty(sid) || sid.Contains('\\'))
            throw new ArgumentException("Invalid SID.", nameof(sid));

        var access = (write ? KeyRead | KeyWrite : KeyRead) | KeyWow6464Key;
        using var users = new SafeRegistryHandle(HKeyUsers, ownsHandle: false);

        var error = RegOpenKeyEx(users, sid, RegOptionOpenLink, access, out var current);
        if (error == ErrorFileNotFound)
        {
            current.Dispose();
            throw new InvalidOperationException($"User hive {sid} is not loaded.");
        }
        ThrowOnError(error, current, $@"HKEY_USERS\{sid}");
        var path = $@"HKEY_USERS\{sid}";
        RejectLink(current, sid, path);

        foreach (var segment in subKey.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            path += "\\" + segment;
            error = RegOpenKeyEx(current, segment, RegOptionOpenLink, access, out var next);
            if (error == ErrorFileNotFound)
            {
                next.Dispose();
                if (!create)
                {
                    current.Dispose();
                    return null;
                }
                // REG_OPTION_OPEN_LINK also makes a key that appeared in the meantime open as itself, so the check
                // below still catches a link planted between the open and the create.
                error = RegCreateKeyEx(current, segment, 0, null, RegOptionOpenLink, access, IntPtr.Zero, out next, out _);
            }
            current.Dispose();
            ThrowOnError(error, next, path);
            current = next;
            RejectLink(current, sid, path);
        }

        return RegistryKey.FromHandle(current, RegistryView.Registry64);
    }

    private void RejectLink(SafeRegistryHandle key, string sid, string path)
    {
        if (!IsSymbolicLink(key))
            return;
        key.Dispose();
        logger.LogWarning(
            "SECURITY: {Path} in the hive of {Sid} is a registry symbolic link; refusing to follow it or change anything under it.",
            path, sid);
        throw new RegistrySymbolicLinkException(path);
    }

    private static void ThrowOnError(int error, SafeRegistryHandle handle, string path)
    {
        if (error == ErrorSuccess)
            return;
        handle.Dispose();
        var message = $"{path}: {new Win32Exception(error).Message}";
        throw error == ErrorAccessDenied ? new UnauthorizedAccessException(message) : new IOException(message);
    }

    [LibraryImport("advapi32.dll", EntryPoint = "RegOpenKeyExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegOpenKeyEx(SafeRegistryHandle key, string subKey, uint options, int samDesired, out SafeRegistryHandle result);

    [LibraryImport("advapi32.dll", EntryPoint = "RegCreateKeyExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegCreateKeyEx(SafeRegistryHandle key, string subKey, uint reserved, string? className, uint options,
        int samDesired, IntPtr securityAttributes, out SafeRegistryHandle result, out uint disposition);

    [LibraryImport("advapi32.dll", EntryPoint = "RegQueryValueExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegQueryValueEx(SafeRegistryHandle key, string valueName, IntPtr reserved, out uint type, IntPtr data, ref uint dataSize);
}
