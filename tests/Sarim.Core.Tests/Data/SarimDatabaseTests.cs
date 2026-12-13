using Sarim.Core.Data;
using Sarim.Core.Models;
using Microsoft.Data.Sqlite;

namespace Sarim.Core.Tests.Data;

public class SarimDatabaseTests : DatabaseTestBase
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
        Assert.Equal((long)SarimDatabase.SchemaVersion, await ScalarAsync("PRAGMA user_version;"));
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
    public async Task Upgrade_from_v2_renames_legacy_workstation_lock_rows()
    {
        // A v0.4.x database: schema v2 with a lock row stored under the legacy type name.
        await using (var conn = await Db.OpenAsync())
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"""
                INSERT INTO locks (type, created_utc, status) VALUES ('{SarimDatabase.LegacyWorkstationLockTypeName}', 0, 'Active');
                INSERT INTO locks (type, created_utc, status) VALUES ('Timer', 0, 'Active');
                PRAGMA user_version = 2;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        await Db.InitializeAsync();

        var locks = await new LockRepository(Db).GetActiveAsync();
        Assert.Equal([LockType.WorkstationLock, LockType.Timer], locks.Select(l => l.Type));
        Assert.Equal((long)SarimDatabase.SchemaVersion, await ScalarAsync("PRAGMA user_version;"));
    }

    [Fact]
    public async Task Initialize_creates_missing_directories()
    {
        var nested = Path.Combine(TempDirectory, "a", "b", "sarim.db");
        var db = new SarimDatabase(nested);

        await db.InitializeAsync();

        Assert.True(File.Exists(nested));
        SqliteConnection.ClearAllPools();
    }
}
