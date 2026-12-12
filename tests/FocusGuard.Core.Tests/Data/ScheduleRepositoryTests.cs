using FocusGuard.Core.Data;
using FocusGuard.Core.Models;

namespace FocusGuard.Core.Tests.Data;

public class ScheduleRepositoryTests : DatabaseTestBase
{
    private long _blockListId;
    private ScheduleRepository Repo => new(Db);

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _blockListId = (await new BlockListRepository(Db).CreateAsync("Social")).Id;
    }

    private Schedule NewSchedule(params TimeWindow[] windows) =>
        new() { Name = "Work hours", BlockListId = _blockListId, Windows = windows };

    [Fact]
    public async Task Schedule_with_windows_round_trips()
    {
        var created = await Repo.CreateAsync(NewSchedule(
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 30)),
            new TimeWindow(DayOfWeek.Friday, new TimeOnly(22, 0), new TimeOnly(2, 0))));

        var read = await Repo.GetAsync(created.Id);

        Assert.NotNull(read);
        Assert.True(created.Id > 0);
        Assert.Equal("Work hours", read.Name);
        Assert.Equal(_blockListId, read.BlockListId);
        Assert.Equal(created.Windows, read.Windows);
    }

    [Fact]
    public async Task Update_replaces_windows_and_fields()
    {
        var created = await Repo.CreateAsync(NewSchedule(
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0))));
        var changed = created with
        {
            Name = "Evenings",
            Enabled = false,
            Windows = [new TimeWindow(DayOfWeek.Tuesday, new TimeOnly(18, 0), new TimeOnly(23, 0))],
        };

        Assert.True(await Repo.UpdateAsync(changed));

        var read = (await Repo.GetAsync(created.Id))!;
        Assert.Equal("Evenings", read.Name);
        Assert.False(read.Enabled);
        Assert.Equal(DayOfWeek.Tuesday, Assert.Single(read.Windows).Day);
    }

    [Fact]
    public async Task Delete_removes_schedule()
    {
        var created = await Repo.CreateAsync(NewSchedule(
            new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0))));

        Assert.True(await Repo.DeleteAsync(created.Id));
        Assert.Null(await Repo.GetAsync(created.Id));
    }

    [Fact]
    public async Task Deleting_blocklist_removes_its_schedules()
    {
        await Repo.CreateAsync(NewSchedule(new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0))));

        await new BlockListRepository(Db).DeleteAsync(_blockListId);

        Assert.Empty(await Repo.GetAllAsync());
    }
}
