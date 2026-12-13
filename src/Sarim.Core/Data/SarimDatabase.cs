using Microsoft.Data.Sqlite;

namespace Sarim.Core.Data;

/// <summary>
/// Owns the SQLite file (default <c>%ProgramData%\Sarim\sarim.db</c>), runs schema
/// migrations and hands out configured connections. Timestamps are stored as UTC ticks.
/// </summary>
public sealed class SarimDatabase
{
    public const int SchemaVersion = 3;

    /// <summary>
    /// Legacy v0.4.x name of <see cref="Models.LockType.WorkstationLock"/> as stored in <c>locks.type</c>.
    /// Kept only so the v3 migration can rewrite old rows; never written by current code.
    /// </summary>
    public const string LegacyWorkstationLockTypeName = "FrozenTurkey";

    private readonly string _connectionString;

    public SarimDatabase(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true,
            DefaultTimeout = 30,
        }.ToString();
    }

    public static SarimDatabase CreateDefault() => new(SarimPaths.DatabasePath);

    public string DatabasePath { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);

        await using var conn = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await conn.ExecuteAsync("PRAGMA journal_mode = WAL;", cancellationToken).ConfigureAwait(false);

        var version = Convert.ToInt32(await conn.ScalarAsync("PRAGMA user_version;", cancellationToken).ConfigureAwait(false));
        if (version >= SchemaVersion)
            return;

        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (version < 1)
            await conn.ExecuteAsync(SchemaV1, cancellationToken, tx).ConfigureAwait(false);
        if (version < 2)
            await conn.ExecuteAsync(SchemaV2, cancellationToken, tx).ConfigureAwait(false);
        if (version < 3)
            await conn.ExecuteAsync(SchemaV3, cancellationToken, tx).ConfigureAwait(false);
        await conn.ExecuteAsync($"PRAGMA user_version = {SchemaVersion};", cancellationToken, tx).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var conn = new SqliteConnection(_connectionString);
        try
        {
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await conn.ExecuteAsync("PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;", cancellationToken).ConfigureAwait(false);
            return conn;
        }
        catch
        {
            await conn.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private const string SchemaV1 = """
        CREATE TABLE IF NOT EXISTS block_lists (
            id           INTEGER PRIMARY KEY,
            name         TEXT    NOT NULL UNIQUE COLLATE NOCASE,
            enabled      INTEGER NOT NULL DEFAULT 1,
            created_utc  INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS block_rules (
            id             INTEGER PRIMARY KEY,
            block_list_id  INTEGER NOT NULL REFERENCES block_lists(id) ON DELETE CASCADE,
            rule_type      TEXT    NOT NULL,
            value          TEXT    NOT NULL,
            UNIQUE (block_list_id, rule_type, value)
        );

        CREATE TABLE IF NOT EXISTS schedules (
            id             INTEGER PRIMARY KEY,
            name           TEXT    NOT NULL,
            block_list_id  INTEGER NOT NULL REFERENCES block_lists(id) ON DELETE CASCADE,
            enabled        INTEGER NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS schedule_windows (
            id             INTEGER PRIMARY KEY,
            schedule_id    INTEGER NOT NULL REFERENCES schedules(id) ON DELETE CASCADE,
            day            INTEGER NOT NULL CHECK (day BETWEEN 0 AND 6),
            start_seconds  INTEGER NOT NULL CHECK (start_seconds BETWEEN 0 AND 86399),
            end_seconds    INTEGER NOT NULL CHECK (end_seconds BETWEEN 0 AND 86399)
        );

        CREATE TABLE IF NOT EXISTS locks (
            id                     INTEGER PRIMARY KEY,
            type                   TEXT    NOT NULL,
            block_list_id          INTEGER NULL,
            schedule_id            INTEGER NULL,
            created_utc            INTEGER NOT NULL,
            status                 TEXT    NOT NULL,
            ended_utc              INTEGER NULL,
            boot_id                TEXT    NULL,
            random_text_length     INTEGER NULL,
            duration_ms            INTEGER NULL,
            elapsed_ms             INTEGER NULL,
            checkpoint_uptime_ms   INTEGER NULL,
            checkpoint_utc         INTEGER NULL,
            checkpoint_boot_id     TEXT    NULL
        );
        CREATE INDEX IF NOT EXISTS ix_locks_status ON locks(status);

        CREATE TABLE IF NOT EXISTS logs (
            id             INTEGER PRIMARY KEY,
            timestamp_utc  INTEGER NOT NULL,
            kind           TEXT    NOT NULL,
            category       TEXT    NOT NULL,
            detail         TEXT    NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_logs_kind_time ON logs(kind, timestamp_utc);
        CREATE INDEX IF NOT EXISTS ix_logs_time ON logs(timestamp_utc);
        """;

    /// <summary>v2: machine-wide service settings (see <see cref="SettingsRepository"/>).</summary>
    private const string SchemaV2 = """
        CREATE TABLE IF NOT EXISTS settings (
            key    TEXT PRIMARY KEY,
            value  TEXT NOT NULL
        );
        """;

    /// <summary>v3 (v0.5.0): rename the legacy v0.4 lock type to <c>WorkstationLock</c> so upgraded rows still parse.</summary>
    private const string SchemaV3 =
        $"UPDATE locks SET type = 'WorkstationLock' WHERE type = '{LegacyWorkstationLockTypeName}';";
}
