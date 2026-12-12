using System.Text.Json;
using FocusGuard.Core.IO;

namespace FocusGuard.Core.Enforcement;

/// <summary>Minimal HKLM access. Values are <see cref="int"/> (REG_DWORD) or <see cref="string"/> (REG_SZ).</summary>
public interface IRegistryStore
{
    object? GetValue(string keyPath, string valueName);
    void SetValue(string keyPath, string valueName, object value);
    void DeleteValue(string keyPath, string valueName);
}

/// <summary>
/// Forces Chromium browsers to use the OS resolver (so hosts-file blocks apply) by setting
/// <c>DnsOverHttpsMode=off</c> and <c>BuiltInDnsClientEnabled=0</c> policies while a web block is active.
/// Original values are written to a backup file <i>before</i> anything is changed, so they can be
/// restored exactly — even after a crash or service restart.
/// </summary>
public sealed class DohPolicyManager(IRegistryStore registry, string backupFilePath)
{
    private static readonly string[] BrowserPolicyKeys =
    [
        @"SOFTWARE\Policies\Google\Chrome",
        @"SOFTWARE\Policies\Microsoft\Edge",
        @"SOFTWARE\Policies\BraveSoftware\Brave",
    ];

    public static IReadOnlyList<(string KeyPath, string ValueName, object Value)> DesiredValues { get; } =
        BrowserPolicyKeys.SelectMany(key => new (string, string, object)[]
        {
            (key, "DnsOverHttpsMode", "off"),
            (key, "BuiltInDnsClientEnabled", 0),
        }).ToList();

    public bool IsApplied => File.Exists(backupFilePath);

    /// <summary>Applies the policy values. Returns true when any value had to be changed.</summary>
    public bool Apply()
    {
        if (!IsApplied)
            WriteBackup(DesiredValues.Select(d => BackupEntry.From(d.KeyPath, d.ValueName, registry.GetValue(d.KeyPath, d.ValueName))).ToList());

        var changed = false;
        foreach (var (key, name, value) in DesiredValues)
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

        List<BackupEntry> entries;
        try
        {
            entries = JsonSerializer.Deserialize<List<BackupEntry>>(SafeFile.TryReadAllText(backupFilePath) ?? "[]") ?? [];
        }
        catch (JsonException)
        {
            // Backup is unreadable: the originals are lost, so remove what FocusGuard enforces rather than
            // leaving browsers' secure DNS switched off forever.
            entries = DesiredValues.Select(d => BackupEntry.From(d.KeyPath, d.ValueName, null)).ToList();
        }

        foreach (var entry in entries)
        {
            var original = entry.ToValue();
            if (original is null)
                registry.DeleteValue(entry.KeyPath, entry.ValueName);
            else
                registry.SetValue(entry.KeyPath, entry.ValueName, original);
        }

        File.Delete(backupFilePath);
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
