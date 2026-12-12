using FocusGuard.Core.Models;
using FocusGuard.Core.Rules;
using FocusGuard.Core.Time;
using Microsoft.Data.Sqlite;

namespace FocusGuard.Core.Data;

public sealed class BlockListRepository(FocusGuardDatabase db)
{
    public async Task<BlockList> CreateAsync(string name, CancellationToken ct = default)
    {
        var trimmed = RequireName(name);
        var created = DateTimeOffset.UtcNow;

        await using var conn = await db.OpenAsync(ct);
        var id = (long)(await conn.ScalarAsync(
            "INSERT INTO block_lists (name, enabled, created_utc) VALUES ($name, 1, $created) RETURNING id;", ct, null,
            ("$name", trimmed), ("$created", created.ToDb())))!;

        return new BlockList { Id = id, Name = trimmed, Enabled = true, CreatedUtc = SqliteExtensions.FromDbTicks(created.ToDb()) };
    }

    public async Task<IReadOnlyList<BlockList>> GetAllAsync(CancellationToken ct = default) =>
        await QueryAsync(null, ct);

    public async Task<BlockList?> GetAsync(long id, CancellationToken ct = default) =>
        (await QueryAsync(id, ct)).SingleOrDefault();

    public async Task<bool> RenameAsync(long id, string name, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync("UPDATE block_lists SET name = $name WHERE id = $id;", ct, null,
            ("$name", RequireName(name)), ("$id", id)) == 1;
    }

    public async Task<bool> SetEnabledAsync(long id, bool enabled, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync("UPDATE block_lists SET enabled = $enabled WHERE id = $id;", ct, null,
            ("$enabled", enabled ? 1 : 0), ("$id", id)) == 1;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync("DELETE FROM block_lists WHERE id = $id;", ct, null, ("$id", id)) == 1;
    }

    /// <summary>Adds a normalized rule; if an identical rule already exists it is returned instead.</summary>
    public async Task<BlockRule> AddRuleAsync(long blockListId, RuleType type, string value, CancellationToken ct = default)
    {
        var normalized = RuleNormalizer.Normalize(type, value);

        await using var conn = await db.OpenAsync(ct);
        await conn.ExecuteAsync("""
            INSERT INTO block_rules (block_list_id, rule_type, value) VALUES ($list, $type, $value)
            ON CONFLICT (block_list_id, rule_type, value) DO NOTHING;
            """, ct, null, ("$list", blockListId), ("$type", type.ToString()), ("$value", normalized));

        var id = (long)(await conn.ScalarAsync(
            "SELECT id FROM block_rules WHERE block_list_id = $list AND rule_type = $type AND value = $value;", ct, null,
            ("$list", blockListId), ("$type", type.ToString()), ("$value", normalized)))!;

        return new BlockRule { Id = id, BlockListId = blockListId, Type = type, Value = normalized };
    }

    public async Task<BlockRule?> GetRuleAsync(long ruleId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = conn.Command("SELECT id, block_list_id, rule_type, value FROM block_rules WHERE id = $id;", null, ("$id", ruleId));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)
            ? new BlockRule { Id = r.GetInt64(0), BlockListId = r.GetInt64(1), Type = Enum.Parse<RuleType>(r.GetString(2)), Value = r.GetString(3) }
            : null;
    }

    public async Task<bool> RemoveRuleAsync(long ruleId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync("DELETE FROM block_rules WHERE id = $id;", ct, null, ("$id", ruleId)) == 1;
    }

    private async Task<List<BlockList>> QueryAsync(long? id, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var filter = id is null ? "" : " WHERE id = $id";

        var lists = new List<BlockList>();
        await using (var cmd = conn.Command($"SELECT id, name, enabled, created_utc FROM block_lists{filter} ORDER BY name;", null, ("$id", id)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
                lists.Add(new BlockList
                {
                    Id = r.GetInt64(0),
                    Name = r.GetString(1),
                    Enabled = r.GetInt64(2) != 0,
                    CreatedUtc = SqliteExtensions.FromDbTicks(r.GetInt64(3)),
                });
        }

        var rules = new List<BlockRule>();
        var ruleFilter = id is null ? "" : " WHERE block_list_id = $id";
        await using (var cmd = conn.Command($"SELECT id, block_list_id, rule_type, value FROM block_rules{ruleFilter} ORDER BY id;", null, ("$id", id)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
                rules.Add(new BlockRule
                {
                    Id = r.GetInt64(0),
                    BlockListId = r.GetInt64(1),
                    Type = Enum.Parse<RuleType>(r.GetString(2)),
                    Value = r.GetString(3),
                });
        }

        var byList = rules.ToLookup(x => x.BlockListId);
        return lists.Select(l => l with { Rules = byList[l.Id].ToList() }).ToList();
    }

    private static string RequireName(string name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw new ArgumentException("Blocklist name cannot be blank.", nameof(name));
        return trimmed;
    }
}

public sealed class ScheduleRepository(FocusGuardDatabase db)
{
    public async Task<Schedule> CreateAsync(Schedule schedule, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        var id = (long)(await conn.ScalarAsync(
            "INSERT INTO schedules (name, block_list_id, enabled) VALUES ($name, $list, $enabled) RETURNING id;", ct, tx,
            ("$name", RequireName(schedule.Name)), ("$list", schedule.BlockListId), ("$enabled", schedule.Enabled ? 1 : 0)))!;
        await InsertWindowsAsync(conn, tx, id, schedule.Windows, ct);

        await tx.CommitAsync(ct);
        return schedule with { Id = id };
    }

    public async Task<IReadOnlyList<Schedule>> GetAllAsync(CancellationToken ct = default) => await QueryAsync(null, ct);

    public async Task<Schedule?> GetAsync(long id, CancellationToken ct = default) =>
        (await QueryAsync(id, ct)).SingleOrDefault();

    /// <summary>Updates fields and replaces all windows atomically.</summary>
    public async Task<bool> UpdateAsync(Schedule schedule, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        var changed = await conn.ExecuteAsync(
            "UPDATE schedules SET name = $name, block_list_id = $list, enabled = $enabled WHERE id = $id;", ct, tx,
            ("$name", RequireName(schedule.Name)), ("$list", schedule.BlockListId),
            ("$enabled", schedule.Enabled ? 1 : 0), ("$id", schedule.Id));
        if (changed != 1)
            return false;

        await conn.ExecuteAsync("DELETE FROM schedule_windows WHERE schedule_id = $id;", ct, tx, ("$id", schedule.Id));
        await InsertWindowsAsync(conn, tx, schedule.Id, schedule.Windows, ct);

        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync("DELETE FROM schedules WHERE id = $id;", ct, null, ("$id", id)) == 1;
    }

    private static async Task InsertWindowsAsync(SqliteConnection conn, SqliteTransaction tx, long scheduleId,
        IEnumerable<TimeWindow> windows, CancellationToken ct)
    {
        foreach (var w in windows)
        {
            await conn.ExecuteAsync(
                "INSERT INTO schedule_windows (schedule_id, day, start_seconds, end_seconds) VALUES ($s, $day, $start, $end);",
                ct, tx, ("$s", scheduleId), ("$day", (int)w.Day),
                ("$start", (long)w.Start.ToTimeSpan().TotalSeconds), ("$end", (long)w.End.ToTimeSpan().TotalSeconds));
        }
    }

    private async Task<List<Schedule>> QueryAsync(long? id, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var filter = id is null ? "" : " WHERE id = $id";

        var schedules = new List<Schedule>();
        await using (var cmd = conn.Command($"SELECT id, name, block_list_id, enabled FROM schedules{filter} ORDER BY id;", null, ("$id", id)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
                schedules.Add(new Schedule
                {
                    Id = r.GetInt64(0),
                    Name = r.GetString(1),
                    BlockListId = r.GetInt64(2),
                    Enabled = r.GetInt64(3) != 0,
                });
        }

        var windows = new List<(long ScheduleId, TimeWindow Window)>();
        var wFilter = id is null ? "" : " WHERE schedule_id = $id";
        await using (var cmd = conn.Command($"SELECT schedule_id, day, start_seconds, end_seconds FROM schedule_windows{wFilter} ORDER BY id;", null, ("$id", id)))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
                windows.Add((r.GetInt64(0), new TimeWindow(
                    (DayOfWeek)r.GetInt32(1),
                    TimeOnly.FromTimeSpan(TimeSpan.FromSeconds(r.GetInt64(2))),
                    TimeOnly.FromTimeSpan(TimeSpan.FromSeconds(r.GetInt64(3))))));
        }

        var bySchedule = windows.ToLookup(x => x.ScheduleId, x => x.Window);
        return schedules.Select(s => s with { Windows = bySchedule[s.Id].ToList() }).ToList();
    }

    private static string RequireName(string name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw new ArgumentException("Schedule name cannot be blank.", nameof(name));
        return trimmed;
    }
}

public sealed class LockRepository(FocusGuardDatabase db)
{
    private const string Columns = """
        id, type, block_list_id, schedule_id, created_utc, status, ended_utc, boot_id, random_text_length,
        duration_ms, elapsed_ms, checkpoint_uptime_ms, checkpoint_utc, checkpoint_boot_id
        """;

    public async Task<LockRecord> AddAsync(LockRecord lck, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        var id = (long)(await conn.ScalarAsync("""
            INSERT INTO locks (type, block_list_id, schedule_id, created_utc, status, ended_utc, boot_id, random_text_length,
                               duration_ms, elapsed_ms, checkpoint_uptime_ms, checkpoint_utc, checkpoint_boot_id)
            VALUES ($type, $list, $schedule, $created, $status, $ended, $boot, $textlen,
                    $duration, $elapsed, $cpUptime, $cpUtc, $cpBoot)
            RETURNING id;
            """, ct, null, Parameters(lck)))!;
        return lck with { Id = id };
    }

    public async Task<LockRecord?> GetAsync(long id, CancellationToken ct = default) =>
        (await QueryAsync(" WHERE id = $id", ct, ("$id", id))).SingleOrDefault();

    public async Task<IReadOnlyList<LockRecord>> GetActiveAsync(CancellationToken ct = default) =>
        await QueryAsync(" WHERE status = $status", ct, ("$status", nameof(LockStatus.Active)));

    /// <summary>Persists status, end time and timeline progress.</summary>
    public async Task<bool> UpdateAsync(LockRecord lck, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        var p = Parameters(lck).Append(("$id", (object?)lck.Id)).ToArray();
        return await conn.ExecuteAsync("""
            UPDATE locks SET status = $status, ended_utc = $ended,
                duration_ms = $duration, elapsed_ms = $elapsed, checkpoint_uptime_ms = $cpUptime,
                checkpoint_utc = $cpUtc, checkpoint_boot_id = $cpBoot
            WHERE id = $id;
            """, ct, null, p) == 1;
    }

    private static (string, object?)[] Parameters(LockRecord l) =>
    [
        ("$type", l.Type.ToString()),
        ("$list", l.BlockListId),
        ("$schedule", l.ScheduleId),
        ("$created", l.CreatedUtc.ToDb()),
        ("$status", l.Status.ToString()),
        ("$ended", l.EndedUtc?.ToDb()),
        ("$boot", l.BootId),
        ("$textlen", l.RandomTextLength),
        ("$duration", l.Timeline?.DurationMs),
        ("$elapsed", l.Timeline?.ElapsedMs),
        ("$cpUptime", l.Timeline?.CheckpointUptimeMs),
        ("$cpUtc", l.Timeline?.CheckpointUtc.ToDb()),
        ("$cpBoot", l.Timeline?.CheckpointBootId),
    ];

    private async Task<List<LockRecord>> QueryAsync(string where, CancellationToken ct, params (string, object?)[] p)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = conn.Command($"SELECT {Columns} FROM locks{where} ORDER BY id;", null, p);
        await using var r = await cmd.ExecuteReaderAsync(ct);

        var result = new List<LockRecord>();
        while (await r.ReadAsync(ct))
        {
            var duration = r.GetNullableInt64(9);
            result.Add(new LockRecord
            {
                Id = r.GetInt64(0),
                Type = Enum.Parse<LockType>(r.GetString(1)),
                BlockListId = r.GetNullableInt64(2),
                ScheduleId = r.GetNullableInt64(3),
                CreatedUtc = SqliteExtensions.FromDbTicks(r.GetInt64(4)),
                Status = Enum.Parse<LockStatus>(r.GetString(5)),
                EndedUtc = r.GetNullableInt64(6) is { } ended ? SqliteExtensions.FromDbTicks(ended) : null,
                BootId = r.GetNullableString(7),
                RandomTextLength = r.GetNullableInt64(8) is { } len ? (int)len : null,
                Timeline = duration is null ? null : new LockTimeline(
                    duration.Value, r.GetInt64(10), r.GetInt64(11),
                    SqliteExtensions.FromDbTicks(r.GetInt64(12)), r.GetString(13)),
            });
        }
        return result;
    }
}

public sealed class LogRepository(FocusGuardDatabase db)
{
    public async Task<LogEntry> AddAsync(LogEntry entry, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        var id = (long)(await conn.ScalarAsync(
            "INSERT INTO logs (timestamp_utc, kind, category, detail) VALUES ($ts, $kind, $cat, $detail) RETURNING id;", ct, null,
            ("$ts", entry.TimestampUtc.ToDb()), ("$kind", entry.Kind.ToString()),
            ("$cat", entry.Category), ("$detail", entry.Detail)))!;
        return entry with { Id = id };
    }

    public async Task<IReadOnlyList<LogEntry>> GetRecentAsync(int limit, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var cmd = conn.Command(
            "SELECT id, timestamp_utc, kind, category, detail FROM logs ORDER BY timestamp_utc DESC, id DESC LIMIT $limit;",
            null, ("$limit", Math.Clamp(limit, 1, 10_000)));
        await using var r = await cmd.ExecuteReaderAsync(ct);

        var result = new List<LogEntry>();
        while (await r.ReadAsync(ct))
            result.Add(new LogEntry
            {
                Id = r.GetInt64(0),
                TimestampUtc = SqliteExtensions.FromDbTicks(r.GetInt64(1)),
                Kind = Enum.Parse<LogKind>(r.GetString(2)),
                Category = r.GetString(3),
                Detail = r.GetString(4),
            });
        return result;
    }

    public async Task<int> CountSinceAsync(LogKind kind, DateTimeOffset sinceUtc, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return Convert.ToInt32(await conn.ScalarAsync(
            "SELECT COUNT(*) FROM logs WHERE kind = $kind AND timestamp_utc >= $since;", ct, null,
            ("$kind", kind.ToString()), ("$since", sinceUtc.ToDb())));
    }

    public async Task<int> PruneOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync("DELETE FROM logs WHERE timestamp_utc < $cutoff;", ct, null, ("$cutoff", cutoffUtc.ToDb()));
    }
}
