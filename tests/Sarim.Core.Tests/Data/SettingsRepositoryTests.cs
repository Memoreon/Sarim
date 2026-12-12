using Sarim.Core.Data;
using Sarim.Core.Models;
using Microsoft.Data.Sqlite;

namespace Sarim.Core.Tests.Data;

public class SettingsRepositoryTests : DatabaseTestBase
{
    [Fact]
    public async Task Defaults_enable_doh_enforcement()
    {
        var settings = await new SettingsRepository(Db).GetAsync();

        Assert.True(settings.DohEnforcementEnabled);
    }

    [Fact]
    public async Task Saved_settings_round_trip()
    {
        var repo = new SettingsRepository(Db);

        await repo.SaveAsync(new ServiceSettings { DohEnforcementEnabled = false });

        Assert.False((await repo.GetAsync()).DohEnforcementEnabled);
    }

    [Fact]
    public async Task Saving_twice_overwrites()
    {
        var repo = new SettingsRepository(Db);

        await repo.SaveAsync(new ServiceSettings { DohEnforcementEnabled = false });
        await repo.SaveAsync(new ServiceSettings { DohEnforcementEnabled = true });

        Assert.True((await repo.GetAsync()).DohEnforcementEnabled);
    }

    [Fact]
    public async Task Task_manager_lock_is_off_by_default_and_round_trips()
    {
        var repo = new SettingsRepository(Db);
        Assert.False((await repo.GetAsync()).TaskManagerLockEnabled);

        await repo.SaveAsync(new ServiceSettings { DohEnforcementEnabled = false, TaskManagerLockEnabled = true });

        var saved = await repo.GetAsync();
        Assert.True(saved.TaskManagerLockEnabled);
        Assert.False(saved.DohEnforcementEnabled);
    }

    [Fact]
    public async Task Version_1_database_is_migrated_and_keeps_data()
    {
        var path = Path.Combine(TempDirectory, "v1", "sarim.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var v1 = new SarimDatabase(path);
        await v1.InitializeAsync();
        await new BlockListRepository(v1).CreateAsync("Social");
        await using (var conn = await v1.OpenAsync())
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "DROP TABLE settings; PRAGMA user_version = 1;";
            await cmd.ExecuteNonQueryAsync();
        }
        SqliteConnection.ClearAllPools();

        var reopened = new SarimDatabase(path);
        await reopened.InitializeAsync();

        Assert.Single(await new BlockListRepository(reopened).GetAllAsync());
        Assert.True((await new SettingsRepository(reopened).GetAsync()).DohEnforcementEnabled);
        SqliteConnection.ClearAllPools();
    }
}
