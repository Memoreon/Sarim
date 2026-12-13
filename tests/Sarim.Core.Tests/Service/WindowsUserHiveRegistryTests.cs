using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Sarim.Core.Enforcement;
using Sarim.Service.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Sarim.Core.Tests.Service;

/// <summary>
/// Integration tests against the real registry: the current user's own hive, reached through
/// <c>HKEY_USERS\&lt;SID&gt;</c> exactly like the service does, under a throwaway
/// <c>Software\Sarim.Tests\&lt;guid&gt;</c> key. The real Policies\System key is never touched.
/// </summary>
public sealed class WindowsUserHiveRegistryTests : IDisposable
{
    private const string TestRoot = @"Software\Sarim.Tests";

    private readonly string _sid = WindowsIdentity.GetCurrent().User!.Value;
    private readonly string _scratch = $@"{TestRoot}\{Guid.NewGuid():N}";
    private readonly WindowsUserHiveRegistry _registry = new(NullLogger<WindowsUserHiveRegistry>.Instance);
    private readonly List<string> _links = [];

    public void Dispose()
    {
        foreach (var link in _links)
            DeleteLink(link); // before DeleteSubKeyTree, which would otherwise walk through the link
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

    [Fact]
    public void IsSymbolicLink_tells_links_from_plain_keys()
    {
        Registry.CurrentUser.CreateSubKey($@"{_scratch}\Plain").Dispose();
        var link = CreateLink("Link", "Plain");

        using (var plain = OpenNoFollow($@"{_scratch}\Plain"))
            Assert.False(WindowsUserHiveRegistry.IsSymbolicLink(plain));
        using (var linked = OpenNoFollow(link))
            Assert.True(WindowsUserHiveRegistry.IsSymbolicLink(linked));
    }

    [Fact]
    public void SetValue_aborts_at_an_intermediate_link_without_creating_keys_at_the_target()
    {
        Registry.CurrentUser.CreateSubKey($@"{_scratch}\Target").Dispose();
        CreateLink("Link", "Target");

        Assert.Throws<RegistrySymbolicLinkException>(() =>
            _registry.SetValue(_sid, $@"{_scratch}\Link\Policies\System", "DisableTaskMgr", 1));

        using var target = Registry.CurrentUser.OpenSubKey($@"{_scratch}\Target");
        Assert.Empty(target!.GetSubKeyNames());
        Assert.Empty(target.GetValueNames());
    }

    [Fact]
    public void SetValue_aborts_when_the_final_key_is_a_link()
    {
        Registry.CurrentUser.CreateSubKey($@"{_scratch}\Target").Dispose();
        CreateLink("System", "Target");

        Assert.Throws<RegistrySymbolicLinkException>(() => _registry.SetValue(_sid, $@"{_scratch}\System", "DisableTaskMgr", 1));

        using var target = Registry.CurrentUser.OpenSubKey($@"{_scratch}\Target");
        Assert.Empty(target!.GetValueNames());
    }

    [Fact]
    public void DeleteValue_and_GetValue_abort_at_a_link_and_leave_the_target_alone()
    {
        using (var target = Registry.CurrentUser.CreateSubKey($@"{_scratch}\Target"))
            target.SetValue("DisableTaskMgr", 1, RegistryValueKind.DWord);
        CreateLink("Link", "Target");

        Assert.Throws<RegistrySymbolicLinkException>(() => _registry.DeleteValue(_sid, $@"{_scratch}\Link", "DisableTaskMgr"));
        Assert.Throws<RegistrySymbolicLinkException>(() => _registry.GetValue(_sid, $@"{_scratch}\Link", "DisableTaskMgr"));

        using var check = Registry.CurrentUser.OpenSubKey($@"{_scratch}\Target");
        Assert.Equal(1, check!.GetValue("DisableTaskMgr"));
    }

    // ------------------------------------------------------------ registry link helpers (test-only)

    private const uint RegOptionCreateLink = 0x2;
    private const uint RegOptionOpenLink = 0x8;
    private const int KeyAllAccess = 0xF003F;
    private const int KeyCreateLink = 0x20;
    private const int Delete = 0x10000;
    private const uint RegLink = 6;

    /// <summary>Creates <c>{scratch}\{name}</c> as a REG_LINK to <c>{scratch}\{target}</c> (same hive) and returns its path.</summary>
    private string CreateLink(string name, string target)
    {
        Registry.CurrentUser.CreateSubKey(_scratch).Dispose();
        var path = $@"{_scratch}\{name}";
        using var hkcu = new SafeRegistryHandle(new IntPtr(unchecked((int)0x80000001)), ownsHandle: false);
        Check(RegCreateKeyEx(hkcu, path, 0, null, RegOptionCreateLink, KeyAllAccess | KeyCreateLink, IntPtr.Zero, out var link, out _));
        _links.Add(path);
        using (link)
        {
            var data = Encoding.Unicode.GetBytes($@"\REGISTRY\USER\{_sid}\{_scratch}\{target}"); // no terminator
            Check(RegSetValueEx(link, "SymbolicLinkValue", 0, RegLink, data, data.Length));
        }
        return path;
    }

    private static SafeRegistryHandle OpenNoFollow(string path)
    {
        using var hkcu = new SafeRegistryHandle(new IntPtr(unchecked((int)0x80000001)), ownsHandle: false);
        Check(RegOpenKeyEx(hkcu, path, RegOptionOpenLink, KeyAllAccess, out var key));
        return key;
    }

    private static void DeleteLink(string path)
    {
        using var hkcu = new SafeRegistryHandle(new IntPtr(unchecked((int)0x80000001)), ownsHandle: false);
        if (RegOpenKeyEx(hkcu, path, RegOptionOpenLink, Delete, out var key) != 0)
        {
            key.Dispose();
            return;
        }
        using (key)
            NtDeleteKey(key);
    }

    private static void Check(int error)
    {
        if (error != 0) throw new Win32Exception(error);
    }

    [DllImport("advapi32.dll", EntryPoint = "RegCreateKeyExW", CharSet = CharSet.Unicode)]
    private static extern int RegCreateKeyEx(SafeRegistryHandle key, string subKey, uint reserved, string? className, uint options,
        int samDesired, IntPtr securityAttributes, out SafeRegistryHandle result, out uint disposition);

    [DllImport("advapi32.dll", EntryPoint = "RegOpenKeyExW", CharSet = CharSet.Unicode)]
    private static extern int RegOpenKeyEx(SafeRegistryHandle key, string subKey, uint options, int samDesired, out SafeRegistryHandle result);

    [DllImport("advapi32.dll", EntryPoint = "RegSetValueExW", CharSet = CharSet.Unicode)]
    private static extern int RegSetValueEx(SafeRegistryHandle key, string valueName, int reserved, uint type, byte[] data, int dataSize);

    [DllImport("ntdll.dll")]
    private static extern int NtDeleteKey(SafeRegistryHandle key);
}
