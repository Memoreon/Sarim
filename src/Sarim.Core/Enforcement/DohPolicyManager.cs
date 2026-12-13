using System.Text.Json;
using Sarim.Core.IO;

namespace Sarim.Core.Enforcement;

/// <summary>Minimal HKLM access. Values are <see cref="int"/> (REG_DWORD) or <see cref="string"/> (REG_SZ).</summary>
public interface IRegistryStore
{
    object? GetValue(string keyPath, string valueName);
    void SetValue(string keyPath, string valueName, object value);
    void DeleteValue(string keyPath, string valueName);

    /// <summary>
    /// Deletes <paramref name="keyPath"/> when it holds no values and no subkeys, then each parent that is left empty,
    /// stopping at <c>SOFTWARE\Policies</c>. A no-op for a missing key.
    /// </summary>
    void DeleteKeyIfEmpty(string keyPath);
}

/// <summary>
/// Sets a fixed group of HKLM policy values and restores them exactly. Original values are written to a backup file
/// <i>before</i> anything is changed, so they can be restored even after a crash or service restart.
/// </summary>
public abstract class RegistryPolicyManager(IRegistryStore registry, string backupFilePath,
    IReadOnlyList<(string KeyPath, string ValueName, object Value)> desiredValues)
{
    public bool IsApplied => File.Exists(backupFilePath);

    /// <summary>Applies the policy values. Returns true when any value had to be changed.</summary>
    public bool Apply()
    {
        if (!IsApplied)
            WriteBackup(desiredValues.Select(Capture).ToList());
        else
            BackUpValuesMissingFromBackup();

        var changed = false;
        foreach (var (key, name, value) in desiredValues)
        {
            if (Equals(registry.GetValue(key, name), value))
                continue;

            registry.SetValue(key, name, value);
            changed = true;
        }
        return changed;
    }

    /// <summary>Restores the values captured by the first <see cref="Apply"/>, then deletes the backup.</summary>
    public void Restore()
    {
        if (!IsApplied)
            return;

        // Backup is unreadable: the originals are lost, so remove what Sarim enforces rather than leaving the
        // policies in place forever.
        var entries = ReadBackup() ?? desiredValues.Select(d => BackupEntry.From(d.KeyPath, d.ValueName, null)).ToList();

        foreach (var entry in entries)
        {
            var original = entry.ToValue();
            if (original is null)
                registry.DeleteValue(entry.KeyPath, entry.ValueName);
            else
                registry.SetValue(entry.KeyPath, entry.ValueName, original);
        }

        // A policy key left empty still marks the browser as "managed by your organization" (Firefox shows it).
        foreach (var key in entries.Select(e => e.KeyPath).Distinct(StringComparer.OrdinalIgnoreCase))
            registry.DeleteKeyIfEmpty(key);

        File.Delete(backupFilePath);
    }

    private BackupEntry Capture((string KeyPath, string ValueName, object Value) d) =>
        BackupEntry.From(d.KeyPath, d.ValueName, registry.GetValue(d.KeyPath, d.ValueName));

    /// <summary>
    /// A backup written by an older version (before a value joined this group) lacks that value: record its original
    /// now, before it is first changed, so <see cref="Restore"/> puts it back too.
    /// </summary>
    private void BackUpValuesMissingFromBackup()
    {
        if (ReadBackup() is not { } entries)
            return;

        var missing = desiredValues
            .Where(d => !entries.Any(e => string.Equals(e.KeyPath, d.KeyPath, StringComparison.OrdinalIgnoreCase) &&
                                          string.Equals(e.ValueName, d.ValueName, StringComparison.OrdinalIgnoreCase)))
            .Select(Capture)
            .ToList();
        if (missing.Count > 0)
            WriteBackup([.. entries, .. missing]);
    }

    private List<BackupEntry>? ReadBackup()
    {
        try
        {
            return JsonSerializer.Deserialize<List<BackupEntry>>(SafeFile.TryReadAllText(backupFilePath) ?? "[]") ?? [];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void WriteBackup(List<BackupEntry> entries)
    {
        SafeFile.WriteAllTextAtomic(backupFilePath, JsonSerializer.Serialize(entries));
    }

    private sealed record BackupEntry(string KeyPath, string ValueName, string Kind, int? Dword, string? Text)
    {
        public static BackupEntry From(string key, string name, object? value) => value switch
        {
            null => new(key, name, "absent", null, null),
            int i => new(key, name, "dword", i, null),
            string s => new(key, name, "string", null, s),
            _ => new(key, name, "string", null, value.ToString()),
        };

        public object? ToValue() => Kind switch
        {
            "dword" => Dword,
            "string" => Text,
            _ => null,
        };
    }
}

/// <summary>
/// Forces browsers to use the OS resolver (so hosts-file blocks apply) while a web block is active: Chromium
/// (Chrome/Edge/Brave) gets <c>DnsOverHttpsMode=off</c> and <c>BuiltInDnsClientEnabled=0</c>; Firefox gets its
/// <c>DNSOverHTTPS</c> policy with <c>Enabled=0</c> and <c>Locked=1</c> (SEC-012).
/// </summary>
public sealed class DohPolicyManager(IRegistryStore registry, string backupFilePath)
    : RegistryPolicyManager(registry, backupFilePath, DesiredValues)
{
    public static IReadOnlyList<string> ChromiumPolicyKeys { get; } =
    [
        @"SOFTWARE\Policies\Google\Chrome",
        @"SOFTWARE\Policies\Microsoft\Edge",
        @"SOFTWARE\Policies\BraveSoftware\Brave",
    ];

    public const string FirefoxDohPolicyKey = @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS";

    public static IReadOnlyList<(string KeyPath, string ValueName, object Value)> DesiredValues { get; } =
    [
        .. ChromiumPolicyKeys.SelectMany(key => new (string, string, object)[]
        {
            (key, "DnsOverHttpsMode", "off"),
            (key, "BuiltInDnsClientEnabled", 0),
        }),
        (FirefoxDohPolicyKey, "Enabled", 0),
        (FirefoxDohPolicyKey, "Locked", 1),
    ];
}

/// <summary>
/// Turns off Chromium Guest mode (<c>BrowserGuestModeEnabled=0</c>) while strict web blocking is enforcing: a Guest
/// window runs without extensions, so it would browse past the Sarim extension while the main profile keeps sending
/// heartbeats (SEC-017).
/// </summary>
public sealed class BrowserGuestModePolicyManager(IRegistryStore registry, string backupFilePath)
    : RegistryPolicyManager(registry, backupFilePath, DesiredValues)
{
    public static IReadOnlyList<(string KeyPath, string ValueName, object Value)> DesiredValues { get; } =
        DohPolicyManager.ChromiumPolicyKeys.Select(key => (key, "BrowserGuestModeEnabled", (object)0)).ToList();
}
