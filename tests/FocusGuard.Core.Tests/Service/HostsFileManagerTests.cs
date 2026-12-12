using FocusGuard.Core.Enforcement;
using FocusGuard.Service.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusGuard.Core.Tests.Service;

/// <summary>Runs against a temp file — never the real hosts file.</summary>
public sealed class HostsFileManagerTests : IDisposable
{
    private const string Original = "# sample\r\n127.0.0.1 localhost\r\n";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focusguard-tests", Guid.NewGuid().ToString("N"));
    private int _flushes;

    public HostsFileManagerTests() => Directory.CreateDirectory(_dir);

    private string HostsPath => Path.Combine(_dir, "hosts");

    private HostsFileManager NewManager() =>
        new(HostsPath, NullLogger<HostsFileManager>.Instance, flushDns: () => { _flushes++; return true; });

    public void Dispose()
    {
        if (File.Exists(HostsPath)) File.SetAttributes(HostsPath, FileAttributes.Normal);
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Adds_block_while_keeping_existing_entries()
    {
        await File.WriteAllTextAsync(HostsPath, Original);

        var result = await NewManager().EnsureAsync(["reddit.com"], CancellationToken.None);

        Assert.Equal(HostsUpdateResult.Updated, result);
        Assert.Equal(HostsFileContent.Apply(Original, ["reddit.com"]), await File.ReadAllTextAsync(HostsPath));
        Assert.Equal(1, _flushes);
    }

    [Fact]
    public async Task Identical_second_call_does_not_rewrite_or_flush()
    {
        await File.WriteAllTextAsync(HostsPath, Original);
        var manager = NewManager();
        await manager.EnsureAsync(["reddit.com"], CancellationToken.None);

        var result = await manager.EnsureAsync(["reddit.com"], CancellationToken.None);

        Assert.Equal(HostsUpdateResult.Unchanged, result);
        Assert.Equal(1, _flushes);
    }

    [Fact]
    public async Task Empty_list_removes_block()
    {
        await File.WriteAllTextAsync(HostsPath, Original);
        var manager = NewManager();
        await manager.EnsureAsync(["reddit.com"], CancellationToken.None);

        await manager.EnsureAsync([], CancellationToken.None);

        Assert.Equal(Original, await File.ReadAllTextAsync(HostsPath));
    }

    [Fact]
    public async Task External_tampering_is_repaired()
    {
        await File.WriteAllTextAsync(HostsPath, Original);
        var manager = NewManager();
        await manager.EnsureAsync(["reddit.com"], CancellationToken.None);
        await File.WriteAllTextAsync(HostsPath, Original); // user deletes our block

        var result = await manager.EnsureAsync(["reddit.com"], CancellationToken.None);

        Assert.Equal(HostsUpdateResult.Updated, result);
        Assert.Contains("0.0.0.0 reddit.com", await File.ReadAllTextAsync(HostsPath));
    }

    [Fact]
    public async Task Missing_file_is_created()
    {
        var result = await NewManager().EnsureAsync(["reddit.com"], CancellationToken.None);

        Assert.Equal(HostsUpdateResult.Updated, result);
        Assert.Contains("0.0.0.0 reddit.com", await File.ReadAllTextAsync(HostsPath));
    }

    [Fact]
    public async Task Read_only_file_is_updated_and_stays_read_only()
    {
        await File.WriteAllTextAsync(HostsPath, Original);
        File.SetAttributes(HostsPath, FileAttributes.ReadOnly);

        var result = await NewManager().EnsureAsync(["reddit.com"], CancellationToken.None);

        Assert.Equal(HostsUpdateResult.Updated, result);
        Assert.True(File.GetAttributes(HostsPath).HasFlag(FileAttributes.ReadOnly));
    }
}
