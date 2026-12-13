using Sarim.Core.Tests.TestDoubles;
using Sarim.Service.Ipc;

namespace Sarim.Core.Tests.Service;

public class UnlockChallengeStoreTests
{
    private readonly FakeClock _clock = new();
    private readonly UnlockChallengeStore _store;

    public UnlockChallengeStoreTests() => _store = new UnlockChallengeStore(_clock);

    private string Issue(long lockId = 1, int length = 50)
    {
        Assert.True(_store.TryIssue(lockId, length, out var text, out _));
        return text;
    }

    [Theory]
    [InlineData(40, 4_800)]
    [InlineData(50, 6_000)]
    [InlineData(80, 9_600)]
    public void Minimum_typing_time_is_120ms_per_character(int length, int expectedMs) =>
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), UnlockChallengeStore.MinimumTypingTime(length));

    [Fact]
    public void Answer_faster_than_typing_speed_is_rejected_and_burns_the_challenge()
    {
        Issue(length: 50);
        _clock.Advance(UnlockChallengeStore.MinimumTypingTime(50) - TimeSpan.FromMilliseconds(1));

        Assert.Equal(ChallengeTakeOutcome.TooFast, _store.Take(1).Outcome);
        Assert.Equal(ChallengeTakeOutcome.Missing, _store.Take(1).Outcome);
        Assert.Equal(UnlockChallengeStore.BackoffFor(1), _store.RemainingBackoff(1));
    }

    [Fact]
    public void Answer_after_the_typing_time_is_ready()
    {
        var text = Issue(length: 50);
        _clock.Advance(UnlockChallengeStore.MinimumTypingTime(50));

        var take = _store.Take(1);

        Assert.Equal(ChallengeTakeOutcome.Ready, take.Outcome);
        Assert.Equal(text, take.Text);
    }

    [Fact]
    public void Moving_the_wall_clock_does_not_count_as_typing_time()
    {
        Issue(length: 50);
        _clock.SetWallClock(_clock.UtcNow.AddHours(1));

        Assert.Equal(ChallengeTakeOutcome.TooFast, _store.Take(1).Outcome);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    [InlineData(8, 256)]
    [InlineData(9, 300)]
    [InlineData(50, 300)]
    public void Backoff_doubles_per_failure_up_to_five_minutes(int failures, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), UnlockChallengeStore.BackoffFor(failures));

    [Fact]
    public void No_challenge_is_issued_during_the_cool_down()
    {
        _store.RecordFailure(1);
        _store.RecordFailure(1);

        Assert.False(_store.TryIssue(1, 50, out _, out var retryAfter));
        Assert.Equal(TimeSpan.FromSeconds(4), retryAfter);
        Assert.True(_store.TryIssue(2, 50, out _, out _)); // other locks are unaffected

        _clock.Advance(TimeSpan.FromSeconds(4));
        Assert.True(_store.TryIssue(1, 50, out _, out _));
    }

    [Fact]
    public void Reset_clears_the_failure_history()
    {
        _store.RecordFailure(1);
        _store.RecordFailure(1);
        _store.Reset(1);

        Assert.Equal(TimeSpan.Zero, _store.RemainingBackoff(1));
        Assert.Equal(TimeSpan.FromSeconds(2), _store.RecordFailure(1));
    }

    [Fact]
    public void Challenges_expire_and_do_not_survive_a_reboot()
    {
        Issue(lockId: 1);
        Issue(lockId: 2);
        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(ChallengeTakeOutcome.Missing, _store.Take(1).Outcome);

        _clock.Reboot(TimeSpan.FromMinutes(1));
        Assert.Equal(ChallengeTakeOutcome.Missing, _store.Take(2).Outcome);
    }
}

public class ConsoleSessionValidatorTests
{
    [Fact]
    public void Not_enforced_in_development_allows_any_caller() =>
        Assert.True(new ConsoleSessionValidator(enforce: false).IsInteractiveConsoleCaller(IpcCaller.Unknown));

    [Fact]
    public void Enforced_rejects_a_caller_whose_process_is_unknown() =>
        Assert.False(new ConsoleSessionValidator(enforce: true).IsInteractiveConsoleCaller(IpcCaller.Unknown));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(int.MaxValue - 1)] // not a running process
    public void Enforced_rejects_invalid_or_missing_processes(int pid) =>
        Assert.False(new ConsoleSessionValidator(enforce: true).IsInteractiveConsoleCaller(new IpcCaller(pid)));
}
