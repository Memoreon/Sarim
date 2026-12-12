using FocusGuard.Core.Models;

namespace FocusGuard.Core.Data;

/// <summary>Key/value store behind <see cref="ServiceSettings"/>. Missing keys fall back to the record's defaults.</summary>
public sealed class SettingsRepository(FocusGuardDatabase db)
{
    private const string DohKey = "doh_enforcement_enabled";

    public async Task<ServiceSettings> GetAsync(CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        var doh = await conn.ScalarAsync("SELECT value FROM settings WHERE key = $key;", ct, null, ("$key", DohKey)) as string;

        var defaults = new ServiceSettings();
        return defaults with { DohEnforcementEnabled = doh is null ? defaults.DohEnforcementEnabled : doh == "1" };
    }

    public async Task SaveAsync(ServiceSettings settings, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        await conn.ExecuteAsync(
            "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = excluded.value;",
            ct, null, ("$key", DohKey), ("$value", settings.DohEnforcementEnabled ? "1" : "0"));
    }
}
