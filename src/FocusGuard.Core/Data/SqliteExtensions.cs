using Microsoft.Data.Sqlite;

namespace FocusGuard.Core.Data;

internal static class SqliteExtensions
{
    public static SqliteCommand Command(this SqliteConnection conn, string sql, SqliteTransaction? tx = null,
        params (string Name, object? Value)[] parameters)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    public static async Task<int> ExecuteAsync(this SqliteConnection conn, string sql, CancellationToken ct,
        SqliteTransaction? tx = null, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = conn.Command(sql, tx, parameters);
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public static async Task<object?> ScalarAsync(this SqliteConnection conn, string sql, CancellationToken ct,
        SqliteTransaction? tx = null, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = conn.Command(sql, tx, parameters);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
    }

    public static long ToDb(this DateTimeOffset value) => value.UtcTicks;

    public static DateTimeOffset FromDbTicks(long ticks) => new(ticks, TimeSpan.Zero);

    public static long? GetNullableInt64(this SqliteDataReader r, int ordinal) =>
        r.IsDBNull(ordinal) ? null : r.GetInt64(ordinal);

    public static string? GetNullableString(this SqliteDataReader r, int ordinal) =>
        r.IsDBNull(ordinal) ? null : r.GetString(ordinal);
}
