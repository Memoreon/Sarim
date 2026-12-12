using FocusGuard.Core.Enforcement;
using Microsoft.Win32;

namespace FocusGuard.Service.Infrastructure;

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
}
