using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;

namespace FocusGuard.Core.Tests.Ipc;

public class ServiceStatusEditabilityTests
{
    private static LockSummary Lock(long? listId, bool enforcing, LockType type = LockType.Timer, double? remaining = 60) =>
        new(1, type, LockStatus.Active, listId, null, enforcing, remaining, type == LockType.RandomText);

    private static ServiceStatus Status(params LockSummary[] locks) =>
        new("1.0", false, false, locks.Any(l => l.IsEnforcing), locks, 0, DateTimeOffset.UnixEpoch, []);

    [Fact]
    public void Lists_are_editable_without_locks() =>
        Assert.True(Status().IsBlockListEditable(5));

    [Fact]
    public void Enforcing_lock_on_the_list_freezes_it() =>
        Assert.False(Status(Lock(5, true)).IsBlockListEditable(5));

    [Fact]
    public void Lock_on_another_list_does_not_freeze_it() =>
        Assert.True(Status(Lock(6, true)).IsBlockListEditable(5));

    [Fact]
    public void Global_enforcing_lock_freezes_every_list() =>
        Assert.False(Status(Lock(null, true)).IsBlockListEditable(5));

    [Fact]
    public void Non_enforcing_lock_does_not_freeze() =>
        Assert.True(Status(Lock(5, false, LockType.Schedule)).IsBlockListEditable(5));

    [Fact]
    public void Null_status_means_offline_and_nothing_is_editable() =>
        Assert.False(((ServiceStatus?)null).IsBlockListEditable(5));

    [Fact]
    public void Longest_enforcing_lock_prefers_open_ended_locks()
    {
        var status = Status(Lock(1, true, remaining: 600), Lock(2, true, LockType.Restart, remaining: null), Lock(3, false));

        Assert.Equal(LockType.Restart, status.LongestEnforcingLock()!.Type);
    }

    [Fact]
    public void Longest_enforcing_lock_picks_most_remaining()
    {
        var status = Status(Lock(1, true, remaining: 600), Lock(2, true, remaining: 900));

        Assert.Equal(2, status.LongestEnforcingLock()!.BlockListId);
    }
}
