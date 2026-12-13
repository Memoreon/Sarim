using Sarim.Core.Data;
using Sarim.Core.Enforcement;
using Sarim.Core.Ipc;
using Sarim.Core.Models;
using Sarim.Core.Tests.Data;
using Sarim.Core.Tests.TestDoubles;
using Sarim.Service.Enforcement;
using Sarim.Service.Ipc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Sarim.Core.Tests.Service;

public class CommandDispatcherTests : DatabaseTestBase
{
    private readonly FakeClock _clock = new();
    private readonly FakeGuard _guard = new();
    private readonly FakeSessionValidator _sessions = new();
    private UnlockChallengeStore _challenges = null!;
    private const string DataDirectory = @"C:\Sarim\dev-data";
    private CommandDispatcher _dispatcher = null!;
    private HeartbeatTracker _heartbeats = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var lists = new BlockListRepository(Db);
        var schedules = new ScheduleRepository(Db);
        var locks = new LockRepository(Db);
        var logs = new LogRepository(Db);
        var engine = new EnforcementEngine(lists, schedules, locks, logs, _clock, TimeZoneInfo.Utc,
            NullLogger<EnforcementEngine>.Instance);
        _heartbeats = new HeartbeatTracker(_clock);
        _challenges = new UnlockChallengeStore(_clock);
        _dispatcher = new CommandDispatcher(lists, schedules, locks, logs, new SettingsRepository(Db), engine, _clock, _guard,
            _challenges, _sessions, _heartbeats, TimeZoneInfo.Utc, NullLogger<CommandDispatcher>.Instance,
            new ServiceDataLocation(DataDirectory));
    }

    private Task<IpcResponse> Send(string command) => _dispatcher.HandleAsync(new IpcRequest(command), Caller, CancellationToken.None);

    private Task<IpcResponse> Send<T>(string command, T payload) =>
        _dispatcher.HandleAsync(IpcRequest.Create(command, payload), Caller, CancellationToken.None);

    private static readonly IpcCaller Caller = new(4242);

    /// <summary>Lets enough monotonic time pass for a person to type a challenge of <paramref name="length"/> characters.</summary>
    private void TypeFor(int length) => _clock.Advance(UnlockChallengeStore.MinimumTypingTime(length) + TimeSpan.FromMilliseconds(1));

    private async Task<TResult> Ok<TResult>(string command, object payload)
    {
        var response = await Send(command, payload);
        Assert.True(response.Success, response.Error);
        return response.GetPayload<TResult>()!;
    }

    private async Task<BlockList> NewListWithRule(string name = "Social", string domain = "reddit.com")
    {
        var list = await Ok<BlockList>(IpcCommands.CreateBlockList, new CreateBlockListRequest(name));
        await Ok<BlockRule>(IpcCommands.AddRule, new AddRuleRequest(list.Id, RuleType.Domain, domain));
        return list;
    }

    private Task<LockSummary> LockList(long listId, double seconds = 1800) =>
        Ok<LockSummary>(IpcCommands.CreateLock, new CreateLockRequest(LockType.Timer, listId, DurationSeconds: seconds));

    [Fact]
    public async Task Unknown_command_is_rejected()
    {
        var response = await Send("nope");

        Assert.False(response.Success);
        Assert.Equal(IpcErrorCodes.UnknownCommand, response.ErrorCode);
    }

    [Fact]
    public async Task Created_list_and_rule_are_returned_by_list_command()
    {
        await NewListWithRule();

        var response = await Send(IpcCommands.GetBlockLists);
        var lists = response.GetPayload<List<BlockList>>()!;

        Assert.Equal("reddit.com", Assert.Single(Assert.Single(lists).Rules).Value);
    }

    [Fact]
    public async Task Invalid_rule_value_is_an_invalid_request()
    {
        var list = await Ok<BlockList>(IpcCommands.CreateBlockList, new CreateBlockListRequest("Social"));

        var response = await Send(IpcCommands.AddRule, new AddRuleRequest(list.Id, RuleType.Domain, "not a domain"));

        Assert.Equal(IpcErrorCodes.InvalidRequest, response.ErrorCode);
    }

    [Fact]
    public async Task Removing_rule_from_locked_list_is_refused()
    {
        var list = await NewListWithRule();
        await LockList(list.Id);
        var rule = (await Ok<List<BlockList>>(IpcCommands.GetBlockLists, new { }))[0].Rules[0];

        var response = await Send(IpcCommands.RemoveRule, new IdRequest(rule.Id));

        Assert.Equal(IpcErrorCodes.LockActive, response.ErrorCode);
    }

    [Fact]
    public async Task Adding_rule_to_locked_list_is_allowed()
    {
        var list = await NewListWithRule();
        await LockList(list.Id);

        var response = await Send(IpcCommands.AddRule, new AddRuleRequest(list.Id, RuleType.Domain, "x.com"));

        Assert.True(response.Success);
    }

    [Fact]
    public async Task Disabling_or_deleting_locked_list_is_refused()
    {
        var list = await NewListWithRule();
        await LockList(list.Id);

        Assert.Equal(IpcErrorCodes.LockActive,
            (await Send(IpcCommands.SetBlockListEnabled, new SetEnabledRequest(list.Id, false))).ErrorCode);
        Assert.Equal(IpcErrorCodes.LockActive,
            (await Send(IpcCommands.DeleteBlockList, new IdRequest(list.Id))).ErrorCode);
    }

    [Fact]
    public async Task Deleting_missing_list_is_not_found()
    {
        Assert.Equal(IpcErrorCodes.NotFound, (await Send(IpcCommands.DeleteBlockList, new IdRequest(999))).ErrorCode);
    }

    [Fact]
    public async Task Timer_lock_is_created_enforcing()
    {
        var list = await NewListWithRule();

        var summary = await LockList(list.Id, seconds: 600);

        Assert.True(summary.IsEnforcing);
        Assert.Equal(600, summary.RemainingSeconds);
    }

    [Fact]
    public async Task Timer_lock_without_positive_duration_is_invalid()
    {
        var response = await Send(IpcCommands.CreateLock, new CreateLockRequest(LockType.Timer, null, DurationSeconds: 0));

        Assert.Equal(IpcErrorCodes.InvalidRequest, response.ErrorCode);
    }

    [Theory]
    [InlineData(1e20)]
    [InlineData(double.MaxValue)]
    [InlineData(366 * 86400.0 + 1)]
    [InlineData(-1)]
    public async Task Out_of_range_lock_duration_is_invalid_not_an_internal_error(double seconds)
    {
        // TimeSpan.FromSeconds(1e20) throws OverflowException; it must be rejected before conversion.
        // (NaN/Infinity cannot arrive: the IPC JSON options reject named floating-point literals.)
        var response = await Send(IpcCommands.CreateLock, new CreateLockRequest(LockType.Timer, null, DurationSeconds: seconds));

        Assert.False(response.Success);
        Assert.Equal(IpcErrorCodes.InvalidRequest, response.ErrorCode);
    }

    [Fact]
    public async Task Correct_random_text_unlocks_and_list_becomes_editable()
    {
        var list = await NewListWithRule();
        var lck = await Ok<LockSummary>(IpcCommands.CreateLock,
            new CreateLockRequest(LockType.RandomText, list.Id, RandomTextLength: 40));

        var challenge = await Ok<UnlockChallenge>(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));
        TypeFor(challenge.Text.Length);
        var unlock = await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, challenge.Text));

        Assert.True(unlock.Success, unlock.Error);
        Assert.Equal(40, challenge.Text.Length);
        Assert.True((await Send(IpcCommands.DeleteBlockList, new IdRequest(list.Id))).Success);
    }

    [Fact]
    public async Task Wrong_text_fails_and_challenge_cannot_be_reused()
    {
        var list = await NewListWithRule();
        var lck = await Ok<LockSummary>(IpcCommands.CreateLock,
            new CreateLockRequest(LockType.RandomText, list.Id, RandomTextLength: 40));
        var challenge = await Ok<UnlockChallenge>(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));

        TypeFor(challenge.Text.Length);
        var wrong = await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, "wrong"));
        var reuse = await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, challenge.Text));

        Assert.False(wrong.Success);
        Assert.False(reuse.Success);
        Assert.Equal(IpcErrorCodes.LockActive, (await Send(IpcCommands.DeleteBlockList, new IdRequest(list.Id))).ErrorCode);
    }

    [Fact]
    public async Task Instant_scripted_unlock_is_rejected_and_starts_a_cool_down()
    {
        var list = await NewListWithRule();
        var lck = await Ok<LockSummary>(IpcCommands.CreateLock,
            new CreateLockRequest(LockType.RandomText, list.Id, RandomTextLength: 40));

        var challenge = await Ok<UnlockChallenge>(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));
        _clock.Advance(TimeSpan.FromMilliseconds(50)); // a script, not a person typing 40 characters
        var scripted = await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, challenge.Text));
        var tooSoon = await Send(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));

        Assert.False(scripted.Success);
        Assert.Contains("Too many unlock attempts", scripted.Error);
        Assert.False(tooSoon.Success);
        Assert.Equal(IpcErrorCodes.LockActive, (await Send(IpcCommands.DeleteBlockList, new IdRequest(list.Id))).ErrorCode);

        _clock.Advance(UnlockChallengeStore.BackoffFor(1));
        Assert.True((await Send(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id))).Success);
    }

    [Fact]
    public async Task Failed_unlocks_back_off_exponentially_and_success_clears_the_history()
    {
        var list = await NewListWithRule();
        var lck = await Ok<LockSummary>(IpcCommands.CreateLock,
            new CreateLockRequest(LockType.RandomText, list.Id, RandomTextLength: 40));

        for (var failures = 1; failures <= 3; failures++)
        {
            var challenge = await Ok<UnlockChallenge>(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));
            TypeFor(challenge.Text.Length);
            Assert.False((await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, "wrong"))).Success);
            Assert.Equal(UnlockChallengeStore.BackoffFor(failures), _challenges.RemainingBackoff(lck.Id));

            _clock.Advance(UnlockChallengeStore.BackoffFor(failures) - TimeSpan.FromMilliseconds(1));
            Assert.False((await Send(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id))).Success);
            _clock.Advance(TimeSpan.FromMilliseconds(1));
        }

        var final = await Ok<UnlockChallenge>(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));
        TypeFor(final.Text.Length);
        Assert.True((await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, final.Text))).Success);
        Assert.Equal(TimeSpan.Zero, _challenges.RemainingBackoff(lck.Id));
    }

    [Theory]
    [InlineData(LockType.Timer)]
    [InlineData(LockType.WorkstationLock)]
    [InlineData(LockType.Restart)]
    [InlineData(LockType.RandomText)]
    public async Task Locks_cannot_be_created_from_outside_the_interactive_console_session(LockType type)
    {
        var list = await NewListWithRule();
        _sessions.Allowed = false;

        var response = await Send(IpcCommands.CreateLock, new CreateLockRequest(type, list.Id, DurationSeconds: 600));
        var status = (await Send(IpcCommands.GetStatus)).GetPayload<ServiceStatus>()!;

        Assert.Equal(IpcErrorCodes.Unauthorized, response.ErrorCode);
        Assert.Equal(Caller, _sessions.LastCaller);
        Assert.Empty(status.Locks);
    }

    [Fact]
    public async Task Status_reports_enforcing_locks_and_guard_state()
    {
        _guard.Strict = false;
        var list = await NewListWithRule();
        await LockList(list.Id);

        var status = (await Send(IpcCommands.GetStatus)).GetPayload<ServiceStatus>()!;

        Assert.False(status.StrictEnforcementAllowed);
        Assert.True(status.AnyLockEnforcing);
        Assert.True(status.WebBlockActive);
        Assert.Single(status.Locks);
    }

    [Fact]
    public async Task Status_reports_the_data_directory_the_service_runs_on()
    {
        var status = (await Send(IpcCommands.GetStatus)).GetPayload<ServiceStatus>()!;

        Assert.Equal(DataDirectory, status.DataDirectory);
    }

    [Fact]
    public async Task Status_reports_extension_heartbeats_per_browser()
    {
        _heartbeats.Record("brave");
        _heartbeats.Record("chrome");
        _clock.Advance(TimeSpan.FromSeconds(10));
        _heartbeats.Record("brave");

        var status = (await Send(IpcCommands.GetStatus)).GetPayload<ServiceStatus>()!;

        Assert.Equal(["brave", "chrome"], status.Browsers.Select(b => b.Browser));
        Assert.True(status.Browsers[0].Connected);
        Assert.False(status.Browsers[1].Connected);
        Assert.NotNull(status.Browsers[1].LastSeenUtc);
    }

    [Fact]
    public async Task Editing_schedule_of_locked_list_is_refused()
    {
        var list = await NewListWithRule();
        var schedule = await Ok<Schedule>(IpcCommands.SaveSchedule, new Schedule
        {
            Name = "Work", BlockListId = list.Id,
            Windows = [new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0))],
        });
        await LockList(list.Id);

        var response = await Send(IpcCommands.SaveSchedule, schedule with { Enabled = false });

        Assert.Equal(IpcErrorCodes.LockActive, response.ErrorCode);
    }

    [Fact]
    public async Task Settings_get_returns_defaults()
    {
        var settings = (await Send(IpcCommands.GetSettings)).GetPayload<ServiceSettings>()!;

        Assert.True(settings.DohEnforcementEnabled);
    }

    [Fact]
    public async Task Settings_set_persists_when_unlocked()
    {
        var response = await Send(IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = false });

        Assert.True(response.Success, response.Error);
        Assert.False((await Send(IpcCommands.GetSettings)).GetPayload<ServiceSettings>()!.DohEnforcementEnabled);
    }

    [Fact]
    public async Task Turning_doh_enforcement_off_is_refused_while_a_lock_enforces()
    {
        var list = await NewListWithRule();
        await LockList(list.Id);

        var response = await Send(IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = false });

        Assert.Equal(IpcErrorCodes.LockActive, response.ErrorCode);
        Assert.True((await Send(IpcCommands.GetSettings)).GetPayload<ServiceSettings>()!.DohEnforcementEnabled);
    }

    [Fact]
    public async Task Turning_doh_enforcement_on_is_allowed_while_a_lock_enforces()
    {
        await Send(IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = false });
        var list = await NewListWithRule();
        await LockList(list.Id);

        var response = await Send(IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = true });

        Assert.True(response.Success, response.Error);
    }

    [Fact]
    public async Task Turning_task_manager_lock_off_is_refused_while_a_lock_enforces()
    {
        await Send(IpcCommands.SaveSettings, new ServiceSettings { TaskManagerLockEnabled = true });
        var list = await NewListWithRule();
        await LockList(list.Id);

        var response = await Send(IpcCommands.SaveSettings, new ServiceSettings { TaskManagerLockEnabled = false });

        Assert.Equal(IpcErrorCodes.LockActive, response.ErrorCode);
        Assert.True((await Send(IpcCommands.GetSettings)).GetPayload<ServiceSettings>()!.TaskManagerLockEnabled);
    }

    [Fact]
    public async Task Turning_task_manager_lock_on_is_allowed_while_a_lock_enforces()
    {
        var list = await NewListWithRule();
        await LockList(list.Id);

        var response = await Send(IpcCommands.SaveSettings, new ServiceSettings { TaskManagerLockEnabled = true });

        Assert.True(response.Success, response.Error);
    }

    /// <summary>Phase 4 audit: every pipe command that could loosen, shorten or cancel protection is refused server-side.</summary>
    [Fact]
    public async Task No_pipe_command_can_loosen_an_enforcing_lock()
    {
        var list = await NewListWithRule();
        var rule = Assert.Single((await Send(IpcCommands.GetBlockLists)).GetPayload<List<BlockList>>()!.Single().Rules);
        var schedule = await Ok<Schedule>(IpcCommands.SaveSchedule, new Schedule
        {
            Name = "Work", BlockListId = list.Id, Enabled = true,
            Windows = [new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0))],
        });
        await Send(IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = true, TaskManagerLockEnabled = true });
        var lck = await LockList(list.Id);

        var attempts = new (string Command, object Payload)[]
        {
            (IpcCommands.RenameBlockList, new RenameBlockListRequest(list.Id, "Renamed")),
            (IpcCommands.SetBlockListEnabled, new SetEnabledRequest(list.Id, false)),
            (IpcCommands.DeleteBlockList, new IdRequest(list.Id)),
            (IpcCommands.RemoveRule, new IdRequest(rule.Id)),
            (IpcCommands.SaveSchedule, schedule with { Enabled = false }),
            (IpcCommands.SaveSchedule, schedule with { Windows = [] }),
            (IpcCommands.DeleteSchedule, new IdRequest(schedule.Id)),
            (IpcCommands.RemoveLock, new IdRequest(lck.Id)),
            (IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = false, TaskManagerLockEnabled = true }),
            (IpcCommands.SaveSettings, new ServiceSettings { DohEnforcementEnabled = true, TaskManagerLockEnabled = false }),
        };

        foreach (var (command, payload) in attempts)
        {
            var response = await _dispatcher.HandleAsync(IpcRequest.Create(command, payload), Caller, CancellationToken.None);
            Assert.False(response.Success, $"{command} should have been refused");
            Assert.Equal(IpcErrorCodes.LockActive, response.ErrorCode);
        }

        // Timer locks cannot be ended early with a random-text challenge either.
        var challenge = await Send(IpcCommands.RequestUnlockChallenge, new IdRequest(lck.Id));
        Assert.False(challenge.Success);
        var submit = await Send(IpcCommands.SubmitUnlockChallenge, new SubmitUnlockRequest(lck.Id, "anything"));
        Assert.False(submit.Success);

        var status = (await Send(IpcCommands.GetStatus)).GetPayload<ServiceStatus>()!;
        Assert.True(status.AnyLockEnforcing);
    }

    [Fact]
    public async Task Oversized_names_are_rejected_as_invalid_requests()
    {
        var response = await Send(IpcCommands.CreateBlockList, new CreateBlockListRequest(new string('x', 500)));

        Assert.Equal(IpcErrorCodes.InvalidRequest, response.ErrorCode);
    }
}
