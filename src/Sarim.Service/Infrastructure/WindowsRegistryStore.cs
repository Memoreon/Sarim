using Sarim.Core.Enforcement;
using Microsoft.Win32;

namespace Sarim.Service.Infrastructure;

/// <summary>HKLM (64-bit view) access for browser policy keys.</summary>
public sealed class WindowsRegistryStore : IRegistryStore
{
    private static RegistryKey Hklm() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public object? GetValue(string keyPath, string valueName)
    {
        using var root = Hklm();
        using var key = root.OpenSubKey(keyPath);
        return key?.GetValue(valueName);
    }

    public void SetValue(string keyPath, string valueName, object value)
    {
        using var root = Hklm();
        using var key = root.CreateSubKey(keyPath, writable: true);
        var kind = value is int ? RegistryValueKind.DWord : RegistryValueKind.String;
        key.SetValue(valueName, value, kind);
    }

    public void DeleteValue(string keyPath, string valueName)
    {
        using var root = Hklm();
        using var key = root.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    public void DeleteKeyIfEmpty(string keyPath)
    {
        const string stopAt = @"SOFTWARE\Policies";
        using var root = Hklm();
        var path = keyPath.Trim('\\');
        while (path.Length > stopAt.Length && path.StartsWith(stopAt + @"\", StringComparison.OrdinalIgnoreCase))
        {
            using (var key = root.OpenSubKey(path))
            {
                if (key is not null && (key.ValueCount > 0 || key.SubKeyCount > 0))
                    return;
            }

            root.DeleteSubKey(path, throwOnMissingSubKey: false);
            path = path[..path.LastIndexOf('\\')];
        }
    }
}
