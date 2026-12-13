using Sarim.Core.Enforcement;
using Sarim.Core.Tests.TestDoubles;

namespace Sarim.Core.Tests.Enforcement;

public sealed class DohPolicyManagerTests : IDisposable
{
    private const string Chrome = @"SOFTWARE\Policies\Google\Chrome";
    private const string Edge = @"SOFTWARE\Policies\Microsoft\Edge";
    private const string Brave = @"SOFTWARE\Policies\BraveSoftware\Brave";
    private const string FirefoxDoh = @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sarim-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeRegistryStore _registry = new();

    private string BackupPath => Path.Combine(_dir, "doh-backup.json");
    private DohPolicyManager NewManager() => new(_registry, BackupPath);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData(Chrome)]
    [InlineData(Edge)]
    [InlineData(Brave)]
    public void Apply_turns_off_DoH_and_builtin_DNS_for_each_browser(string key)
    {
        var manager = NewManager();

        manager.Apply();

        Assert.Equal("off", _registry.GetValue(key, "DnsOverHttpsMode"));
        Assert.Equal(0, _registry.GetValue(key, "BuiltInDnsClientEnabled"));
        Assert.True(manager.IsApplied);
    }

    [Fact]
    public void Apply_turns_off_and_locks_Firefox_DoH()
    {
        NewManager().Apply();

        Assert.Equal(0, _registry.GetValue(FirefoxDoh, "Enabled"));
        Assert.Equal(1, _registry.GetValue(FirefoxDoh, "Locked"));
    }

    [Fact]
    public void Restore_removes_Firefox_DoH_values_and_its_empty_policy_key()
    {
        var manager = NewManager();
        manager.Apply();

        manager.Restore();

        Assert.Null(_registry.GetValue(FirefoxDoh, "Enabled"));
        Assert.Null(_registry.GetValue(FirefoxDoh, "Locked"));
        Assert.Contains(FirefoxDoh, _registry.KeysDeletedIfEmpty);
    }

    [Fact]
    public void Restore_puts_back_a_Firefox_DoH_policy_set_by_an_administrator()
    {
        _registry.SetValue(FirefoxDoh, "Enabled", 1);
        var manager = NewManager();

        manager.Apply();
        manager.Restore();

        Assert.Equal(1, _registry.GetValue(FirefoxDoh, "Enabled"));
        Assert.Null(_registry.GetValue(FirefoxDoh, "Locked"));
    }

    [Fact]
    public void Backup_from_an_older_version_is_extended_before_new_values_are_changed()
    {
        // Written by a version that only managed Chrome's DoH, while a block was active (upgrade mid-lock).
        Directory.CreateDirectory(_dir);
        File.WriteAllText(BackupPath,
            """[{"KeyPath":"SOFTWARE\\Policies\\Google\\Chrome","ValueName":"DnsOverHttpsMode","Kind":"string","Dword":null,"Text":"secure"}]""");
        _registry.SetValue(FirefoxDoh, "Enabled", 1);
        var manager = NewManager();

        manager.Apply();
        Assert.Equal(0, _registry.GetValue(FirefoxDoh, "Enabled"));
        manager.Restore();

        Assert.Equal("secure", _registry.GetValue(Chrome, "DnsOverHttpsMode"));
        Assert.Equal(1, _registry.GetValue(FirefoxDoh, "Enabled"));
        Assert.Null(_registry.GetValue(FirefoxDoh, "Locked"));
        Assert.Null(_registry.GetValue(Edge, "BuiltInDnsClientEnabled"));
    }

    [Fact]
    public void Doh_policies_do_not_touch_Guest_mode()
    {
        NewManager().Apply();

        Assert.Null(_registry.GetValue(Chrome, "BrowserGuestModeEnabled"));
    }

    [Fact]
    public void Restore_puts_back_previous_values_and_deletes_ones_that_did_not_exist()
    {
        _registry.SetValue(Chrome, "DnsOverHttpsMode", "automatic");
        var manager = NewManager();

        manager.Apply();
        manager.Restore();

        Assert.Equal("automatic", _registry.GetValue(Chrome, "DnsOverHttpsMode"));
        Assert.Null(_registry.GetValue(Chrome, "BuiltInDnsClientEnabled"));
        Assert.Null(_registry.GetValue(Edge, "DnsOverHttpsMode"));
        Assert.False(manager.IsApplied);
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void Applying_twice_keeps_the_original_backup()
    {
        _registry.SetValue(Edge, "DnsOverHttpsMode", "secure");
        var manager = NewManager();

        manager.Apply();
        manager.Apply();
        manager.Restore();

        Assert.Equal("secure", _registry.GetValue(Edge, "DnsOverHttpsMode"));
    }

    [Fact]
    public void Backup_survives_a_service_restart()
    {
        _registry.SetValue(Brave, "BuiltInDnsClientEnabled", 1);
        NewManager().Apply();

        NewManager().Restore();

        Assert.Equal(1, _registry.GetValue(Brave, "BuiltInDnsClientEnabled"));
    }

    [Fact]
    public void Apply_reports_when_it_had_to_fix_tampered_values()
    {
        var manager = NewManager();

        Assert.True(manager.Apply());
        Assert.False(manager.Apply());

        _registry.SetValue(Chrome, "DnsOverHttpsMode", "automatic");

        Assert.True(manager.Apply());
        Assert.Equal("off", _registry.GetValue(Chrome, "DnsOverHttpsMode"));
    }

    [Fact]
    public void Restore_without_backup_changes_nothing()
    {
        _registry.SetValue(Chrome, "DnsOverHttpsMode", "off");

        NewManager().Restore();

        Assert.Equal("off", _registry.GetValue(Chrome, "DnsOverHttpsMode"));
    }

    [Fact]
    public void Corrupt_backup_removes_the_enforced_values_instead_of_throwing()
    {
        var manager = NewManager();
        manager.Apply();
        File.WriteAllText(BackupPath, "{broken");

        manager.Restore();

        Assert.Null(_registry.GetValue(Chrome, "DnsOverHttpsMode"));
        Assert.Null(_registry.GetValue(Chrome, "BuiltInDnsClientEnabled"));
        Assert.Null(_registry.GetValue(FirefoxDoh, "Locked"));
        Assert.False(manager.IsApplied);
    }
}
