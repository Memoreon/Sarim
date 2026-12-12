using FocusGuard.Core.IO;

namespace FocusGuard.Core.Tests.Enforcement;

public sealed class SafeFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focusguard-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Atomic_write_creates_directory_and_file()
    {
        var path = Path.Combine(_dir, "sub", "state.json");

        SafeFile.WriteAllTextAtomic(path, "hello");

        Assert.Equal("hello", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Stale_temp_file_left_by_a_crash_is_replaced()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "state.json");
        File.WriteAllText(path + ".tmp", "stale");

        SafeFile.WriteAllTextAtomic(path, "fresh");

        Assert.Equal("fresh", File.ReadAllText(path));
    }

    [Fact]
    public void Planted_temp_symlink_is_removed_not_followed()
    {
        Directory.CreateDirectory(_dir);
        var victim = Path.Combine(_dir, "victim.txt");
        File.WriteAllText(victim, "original");
        var path = Path.Combine(_dir, "state.json");
        try
        {
            File.CreateSymbolicLink(path + ".tmp", victim);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // creating symlinks needs Developer Mode or elevation; nothing to test here
        }

        SafeFile.WriteAllTextAtomic(path, "fresh");

        Assert.Equal("original", File.ReadAllText(victim));
        Assert.Equal("fresh", File.ReadAllText(path));
    }

    [Fact]
    public void Read_returns_null_for_missing_file()
    {
        Assert.Null(SafeFile.TryReadAllText(Path.Combine(_dir, "missing.txt")));
    }

    [Fact]
    public void Read_works_while_another_handle_has_the_file_open_for_writing()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "shared.txt");
        File.WriteAllText(path, "content");

        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal("content", SafeFile.TryReadAllText(path));
    }
}
