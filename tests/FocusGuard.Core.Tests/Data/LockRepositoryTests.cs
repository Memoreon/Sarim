using FocusGuard.Core.Data;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Tests.TestDoubles;

namespace FocusGuard.Core.Tests.Data;

public class LockRepositoryTests : DatabaseTestBase
{
    private LockRepository Repo => new(Db);

    [Fact]
    public async Task Timer_lock_round_trips_including_timeline()
    {
        var clock = new FakeClock();
        var lck = LockEngine.CreateTimer(TimeSpan.FromMinutes(30), blockListId: 3, clock);

        var saved = await Repo.AddAsync(lck);
        var read = await Repo.GetAsync(saved.Id);

        Assert.True(saved.Id > 0);
        Assert.Equal(saved, read);
    }

    [Fact]
    public async Task Restart_and_random_text_fields_round_trip()
    {
        var clock = new FakeClock();
        var restart = await Repo.AddAsync(LockEngine.CreateRestart(null, clock));
        var text = await Repo.AddAsync(LockEngine.CreateRandomText(2, 64, null, clock));

        Assert.Equal(clock.BootId, (await Repo.GetAsync(restart.Id))!.BootId);
        var readText = (await Repo.GetAsync(text.Id))!;
        Assert.Equal(64, readText.RandomTextLength);
        Assert.Null(readText.Timeline);
    }

    [Fact]
    public async Task Update_persists_status_and_timeline_progress()
    {
        var clock = new FakeClock();
        var saved = await Repo.AddAsync(LockEngine.CreateTimer(TimeSpan.FromMinutes(1), 3, clock));
        clock.Advance(TimeSpan.FromMinutes(2));
        var expired = LockEngine.Evaluate(saved, clock, _ => null, TimeZoneInfo.Utc).Lock;

        Assert.True(await Repo.UpdateAsync(expired));

        Assert.Equal(expired, await Repo.GetAsync(saved.Id));
    }

    [Fact]
    public async Task GetActive_excludes_finished_locks()
    {
        var clock = new FakeClock();
        var active = await Repo.AddAsync(LockEngine.CreateTimer(TimeSpan.FromHours(1), 1, clock));
        var finished = await Repo.AddAsync(LockEngine.CreateTimer(TimeSpan.FromHours(1), 2, clock));
        await Repo.UpdateAsync(finished with { Status = LockStatus.Expired, EndedUtc = clock.UtcNow });

        var result = await Repo.GetActiveAsync();

        Assert.Equal(active.Id, Assert.Single(result).Id);
    }
}
