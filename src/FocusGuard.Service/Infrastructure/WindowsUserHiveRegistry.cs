using FocusGuard.Core.Enforcement;
using Microsoft.Win32;

namespace FocusGuard.Service.Infrastructure;

/// <summary>
/// HKEY_USERS access for per-user policies. Only hives that are already loaded (signed-in users) are touched;
/// writing never creates a hive key, so a typo'd or unloaded SID fails instead of littering HKEY_USERS.
/// </summary>
public sealed class WindowsUserHiveRegistry : IUserHiveRegistry
{
    private static RegistryKey Users() => RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);

    public IReadOnlyList<string> GetLoadedHives()
    {
        using var root = Users();
        return root.GetSubKeyNames();
    }

    public object? GetValue(string sid, string subKey, string valueName)
    {
        using var root = Users();
        using var hive = OpenHive(root, sid, writable: false);
        using var key = hive.OpenSubKey(subKey);
        return key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public void SetValue(string sid, string subKey, string valueName, object value)
    {
        using var root = Users();
        // CreateSubKey checks that its *parent* handle is writable (RegistryKey.EnsureWriteable) and throws
        // UnauthorizedAccessException otherwise — even when the subkey already exists. The hive must be opened
        // writable; OpenSubKey still never creates it.
        using var hive = OpenHive(root, sid, writable: true);
        using var key = hive.CreateSubKey(subKey, writable: true);
        key.SetValue(valueName, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
    }

    public void DeleteValue(string sid, string subKey, string valueName)
    {
        using var root = Users();
        using var hive = OpenHive(root, sid, writable: true); // consistent with SetValue; see note there
        using var key = hive.OpenSubKey(subKey, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    private static RegistryKey OpenHive(RegistryKey users, string sid, bool writable) =>
        users.OpenSubKey(sid, writable) ?? throw new InvalidOperationException($"User hive {sid} is not loaded.");
}
