using FocusGuard.Core.Data;
using Microsoft.Data.Sqlite;

namespace FocusGuard.Core.Tests.Data;

public class FocusGuardDatabaseTests : DatabaseTestBase
{
    private async Task<object?> ScalarAsync(string sql)
    {
        await using var conn = await Db.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return await cmd.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Initialize_enables_WAL_journal_mode()
    {
        Assert.Equal("wal", await ScalarAsync("PRAGMA journal_mode;"));
    }

    [Fact]
    public async Task Initialize_creates_all_tables()
    {
        await using var conn = await Db.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
        var tables = new List<string>();
        await using (var reader = await cmd.ExecuteReaderAsync())
            while (await reader.ReadAsync()) tables.Add(reader.GetString(0));

        Assert.Superset(
            new HashSet<string> { "block_lists", "block_rules", "schedules", "schedule_windows", "locks", "logs" },
            tables.ToHashSet());
    }

    [Fact]
    public async Task Initialize_records_schema_version()
    {
        Assert.Equal((long)FocusGuardDatabase.SchemaVersion, await ScalarAsync("PRAGMA user_version;"));
    }

    [Fact]
    public async Task Connections_enforce_foreign_keys()
    {
        Assert.Equal(1L, await ScalarAsync("PRAGMA foreign_keys;"));
    }

    [Fact]
    public async Task Initialize_is_idempotent_and_keeps_data()
    {
        var repo = new BlockListRepository(Db);
        await repo.CreateAsync("Social");

        await Db.InitializeAsync();

        Assert.Single(await repo.GetAllAsync());
    }

    [Fact]
    public async Task Initialize_creates_missing_directories()
    {
        var nested = Path.Combine(TempDirectory, "a", "b", "focusguard.db");
        var db = new FocusGuardDatabase(nested);

        await db.InitializeAsync();

        Assert.True(File.Exists(nested));
        SqliteConnection.ClearAllPools();
    }
}
