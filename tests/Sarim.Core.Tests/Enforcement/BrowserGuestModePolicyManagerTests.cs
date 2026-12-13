using Sarim.Core.Enforcement;
using Sarim.Core.Tests.TestDoubles;

namespace Sarim.Core.Tests.Enforcement;

public sealed class BrowserGuestModePolicyManagerTests : IDisposable
{
    private const string Chrome = @"SOFTWARE\Policies\Google\Chrome";
    private const string Edge = @"SOFTWARE\Policies\Microsoft\Edge";
    private const string Brave = @"SOFTWARE\Policies\BraveSoftware\Brave";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sarim-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeRegistryStore _registry = new();

    private string BackupPath => Path.Combine(_dir, "guest-mode-backup.json");
    private BrowserGuestModePolicyManager NewManager() => new(_registry, BackupPath);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData(Chrome)]
    [InlineData(Edge)]
    [InlineData(Brave)]
    public void Apply_turns_off_Guest_mode_for_each_Chromium_browser(string key)
    {
        var manager = NewManager();

        manager.Apply();

        Assert.Equal(0, _registry.GetValue(key, "BrowserGuestModeEnabled"));
        Assert.True(manager.IsApplied);
    }

    [Fact]
    public void Guest_mode_policy_touches_neither_DoH_nor_Firefox()
    {
        NewManager().Apply();

        Assert.Null(_registry.GetValue(Chrome, "DnsOverHttpsMode"));
        Assert.DoesNotContain(BrowserGuestModePolicyManager.DesiredValues, v => v.KeyPath.Contains("Mozilla", StringComparison.Ordinal));
    }

    [Fact]
    public void Restore_puts_back_an_administrator_value_and_removes_the_rest()
    {
        _registry.SetValue(Edge, "BrowserGuestModeEnabled", 1);
        var manager = NewManager();

        manager.Apply();
        manager.Restore();

        Assert.Equal(1, _registry.GetValue(Edge, "BrowserGuestModeEnabled"));
        Assert.Null(_registry.GetValue(Chrome, "BrowserGuestModeEnabled"));
        Assert.Null(_registry.GetValue(Brave, "BrowserGuestModeEnabled"));
        Assert.False(manager.IsApplied);
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void Apply_reports_when_Guest_mode_was_switched_back_on()
    {
        var manager = NewManager();
        Assert.True(manager.Apply());
        Assert.False(manager.Apply());

        _registry.SetValue(Chrome, "BrowserGuestModeEnabled", 1);

        Assert.True(manager.Apply());
        Assert.Equal(0, _registry.GetValue(Chrome, "BrowserGuestModeEnabled"));
    }
}
