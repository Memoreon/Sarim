using System.Security.Principal;
using FocusGuard.Service.Infrastructure;
using Microsoft.Win32;

namespace FocusGuard.Core.Tests.Service;

/// <summary>
/// Integration tests against the real registry: the current user's own hive, reached through
/// <c>HKEY_USERS\&lt;SID&gt;</c> exactly like the service does, under a throwaway
/// <c>Software\FocusGuard.Tests\&lt;guid&gt;</c> key. The real Policies\System key is never touched.
/// </summary>
public sealed class WindowsUserHiveRegistryTests : IDisposable
{
    private const string TestRoot = @"Software\FocusGuard.Tests";

    private readonly string _sid = WindowsIdentity.GetCurrent().User!.Value;
    private readonly string _scratch = $@"{TestRoot}\{Guid.NewGuid():N}";
    private readonly WindowsUserHiveRegistry _registry = new();

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_scratch, throwOnMissingSubKey: false);
        using var root = Registry.CurrentUser.OpenSubKey(TestRoot, writable: true);
        if (root is { SubKeyCount: 0, ValueCount: 0 })
            Registry.CurrentUser.DeleteSubKey(TestRoot, throwOnMissingSubKey: false);
    }

    [Fact]
    public void Current_user_hive_is_listed_as_loaded() =>
        Assert.Contains(_registry.GetLoadedHives(), h => string.Equals(h, _sid, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void SetValue_creates_a_missing_nested_subkey_and_writes_a_dword()
    {
        var subKey = $@"{_scratch}\Policies\System";

        _registry.SetValue(_sid, subKey, "DisableTaskMgr", 1);

        using var key = Registry.CurrentUser.OpenSubKey(subKey);
        Assert.NotNull(key);
        Assert.Equal(RegistryValueKind.DWord, key.GetValueKind("DisableTaskMgr"));
        Assert.Equal(1, key.GetValue("DisableTaskMgr"));
        Assert.Equal(1, _registry.GetValue(_sid, subKey, "DisableTaskMgr"));
    }

    [Fact]
    public void SetValue_overwrites_in_an_existing_subkey_and_writes_strings()
    {
        Registry.CurrentUser.CreateSubKey(_scratch).Dispose();

        _registry.SetValue(_sid, _scratch, "Value", 0);
        _registry.SetValue(_sid, _scratch, "Value", 1);
        _registry.SetValue(_sid, _scratch, "Text", "%SystemRoot%");

        Assert.Equal(1, _registry.GetValue(_sid, _scratch, "Value"));
        Assert.Equal("%SystemRoot%", _registry.GetValue(_sid, _scratch, "Text")); // not expanded
        using var key = Registry.CurrentUser.OpenSubKey(_scratch);
        Assert.Equal(RegistryValueKind.String, key!.GetValueKind("Text"));
    }

    [Fact]
    public void DeleteValue_removes_the_value_and_tolerates_missing_values_and_keys()
    {
        _registry.SetValue(_sid, _scratch, "DisableTaskMgr", 1);

        _registry.DeleteValue(_sid, _scratch, "DisableTaskMgr");
        _registry.DeleteValue(_sid, _scratch, "DisableTaskMgr");
        _registry.DeleteValue(_sid, $@"{_scratch}\Missing", "DisableTaskMgr");

        Assert.Null(_registry.GetValue(_sid, _scratch, "DisableTaskMgr"));
    }

    [Fact]
    public void Unloaded_hive_fails_without_creating_it()
    {
        const string bogusSid = "S-1-5-21-1-2-3-999999";

        Assert.Throws<InvalidOperationException>(() => _registry.SetValue(bogusSid, _scratch, "DisableTaskMgr", 1));
        Assert.DoesNotContain(_registry.GetLoadedHives(), h => h == bogusSid);
    }
}
