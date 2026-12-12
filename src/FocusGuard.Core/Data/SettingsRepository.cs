using FocusGuard.Core.Models;

namespace FocusGuard.Core.Data;

/// <summary>Key/value store behind <see cref="ServiceSettings"/>. Missing keys fall back to the record's defaults.</summary>
public sealed class SettingsRepository(FocusGuardDatabase db)
{
    private const string DohKey = "doh_enforcement_enabled";
    private const string TaskManagerKey = "task_manager_lock_enabled";

    public async Task<ServiceSettings> GetAsync(CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        async Task<bool?> Flag(string key) =>
            await conn.ScalarAsync("SELECT value FROM settings WHERE key = $key;", ct, null, ("$key", key)) is string v ? v == "1" : null;

        var defaults = new ServiceSettings();
        return defaults with
        {
            DohEnforcementEnabled = await Flag(DohKey) ?? defaults.DohEnforcementEnabled,
            TaskManagerLockEnabled = await Flag(TaskManagerKey) ?? defaults.TaskManagerLockEnabled,
        };
    }

    public async Task SaveAsync(ServiceSettings settings, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        foreach (var (key, on) in new[] { (DohKey, settings.DohEnforcementEnabled), (TaskManagerKey, settings.TaskManagerLockEnabled) })
            await conn.ExecuteAsync(
                "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = excluded.value;",
                ct, null, ("$key", key), ("$value", on ? "1" : "0"));
    }
}
