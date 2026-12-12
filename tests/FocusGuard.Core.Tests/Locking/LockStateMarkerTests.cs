using System.Text.Json;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;

namespace FocusGuard.Core.Tests.Locking;

public sealed class LockStateMarkerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focusguard-tests", Guid.NewGuid().ToString("N"));
    private string MarkerPath => Path.Combine(_dir, "lock-state.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static LockSummary Summary(long id, bool enforcing, double? remaining) =>
        new(id, LockType.Timer, LockStatus.Active, 1, null, enforcing, remaining, false);

    [Fact]
    public void Writes_camel_case_json_that_scripts_can_read()
    {
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var marker = new LockStateMarker(MarkerPath);

        marker.Update([Summary(7, true, 3600)], now);

        using var doc = JsonDocument.Parse(File.ReadAllText(MarkerPath));
        Assert.True(doc.RootElement.GetProperty("anyLockEnforcing").GetBoolean());
        Assert.Equal(now.AddHours(1), doc.RootElement.GetProperty("enforcedUntilUtc").GetDateTimeOffset());
        Assert.False(doc.RootElement.GetProperty("untilRestart").GetBoolean());
    }

    [Fact]
    public void Lock_without_an_end_time_is_open_ended()
    {
        var marker = new LockStateMarker(MarkerPath);

        marker.Update([new LockSummary(3, LockType.Restart, LockStatus.Active, null, null, true, null, false)], DateTimeOffset.UtcNow);

        var state = LockStateMarker.Read(MarkerPath)!;
        Assert.True(state.AnyLockEnforcing);
        Assert.True(state.UntilRestart);
        Assert.Null(state.EnforcedUntilUtc);
    }

    [Fact]
    public void Non_enforcing_locks_do_not_count()
    {
        var marker = new LockStateMarker(MarkerPath);

        marker.Update([Summary(1, false, null)], DateTimeOffset.UtcNow);

        Assert.False(LockStateMarker.Read(MarkerPath)!.AnyLockEnforcing);
    }

    [Fact]
    public void File_is_only_rewritten_when_the_state_changes()
    {
        var marker = new LockStateMarker(MarkerPath);
        var now = DateTimeOffset.UtcNow;

        Assert.True(marker.Update([Summary(1, true, 600)], now));
        Assert.False(marker.Update([Summary(1, true, 599)], now.AddSeconds(1)));
        Assert.True(marker.Update([], now.AddSeconds(2)));
    }

    [Fact]
    public void Read_of_missing_or_corrupt_marker_returns_null()
    {
        Assert.Null(LockStateMarker.Read(MarkerPath));

        Directory.CreateDirectory(_dir);
        File.WriteAllText(MarkerPath, "{oops");
        Assert.Null(LockStateMarker.Read(MarkerPath));
    }

    [Fact]
    public void Json_uses_the_shared_ipc_options()
    {
        var state = new LockStateFile(true, 1, null, true, DateTimeOffset.UnixEpoch);
        var json = JsonSerializer.Serialize(state, IpcJson.Options);
        Assert.Contains("\"anyLockEnforcing\":true", json);
    }
}
