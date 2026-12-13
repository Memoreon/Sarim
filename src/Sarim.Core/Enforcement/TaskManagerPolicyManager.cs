using System.Text.Json;
using System.Text.RegularExpressions;
using Sarim.Core.IO;

namespace Sarim.Core.Enforcement;

/// <summary>
/// Access to per-user registry hives under <c>HKEY_USERS</c>. Sarim.Service runs as LocalSystem, whose
/// HKEY_CURRENT_USER is the SYSTEM profile, so user policies must be written to <c>HKEY_USERS\&lt;SID&gt;</c>.
/// </summary>
public interface IUserHiveRegistry
{
    /// <summary>Names of the subkeys of HKEY_USERS (loaded hives), unfiltered.</summary>
    IReadOnlyList<string> GetLoadedHives();

    object? GetValue(string sid, string subKey, string valueName);
    void SetValue(string sid, string subKey, string valueName, object value);
    void DeleteValue(string sid, string subKey, string valueName);
}

/// <summary>
/// A key on a user-hive path is a registry symbolic link (SEC-001). The operation was aborted before anything under
/// the link was opened, created or changed. An <see cref="IOException"/>, so callers treat it like any other
/// per-hive registry failure.
/// </summary>
public sealed class RegistrySymbolicLinkException(string path)
    : IOException($"{path} is a registry symbolic link; Sarim does not write through registry links.")
{
    public string KeyPath { get; } = path;
}

/// <summary>
/// Sets <c>DisableTaskMgr = 1</c> in every signed-in user's
/// <c>Software\Microsoft\Windows\CurrentVersion\Policies\System</c> key while a strict lock is enforcing, and puts the
/// previous values back afterwards. Like <see cref="DohPolicyManager"/>, each user's original value is written to a
/// backup file <i>before</i> their hive is changed, so restore is exact even after a crash. Users who are signed out
/// at restore time stay in the backup until their hive is loaded again.
/// </summary>
public sealed partial class TaskManagerPolicyManager(IUserHiveRegistry hives, string backupFilePath)
{
    public const string PolicySubKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    public const string ValueName = "DisableTaskMgr";
    private const int Disabled = 1;

    private readonly object _gate = new();

    public bool HasPendingRestore => File.Exists(backupFilePath);

    /// <summary>Local and Microsoft accounts (S-1-5-21-…) and Entra ID accounts (S-1-12-1-…); never .DEFAULT, service SIDs or *_Classes.</summary>
    public static bool IsInteractiveUserSid(string hiveName) => UserSidRegex().IsMatch(hiveName);

    /// <summary>
    /// Disables Task Manager for every signed-in user. Returns true when any hive had to be changed (first apply, a
    /// new sign-in, or a value someone reset). Failures for single hives are collected and thrown together after
    /// all other hives have been handled.
    /// </summary>
    public bool Apply()
    {
        lock (_gate)
        {
            List<BackupEntry> backup;
            var backupLost = false;
            try
            {
                backup = LoadBackup() ?? [];
            }
            catch (JsonException)
            {
                backup = []; // originals are gone; a value of 1 found now is assumed to be Sarim's own
                backupLost = true;
            }

            var users = hives.GetLoadedHives().Where(IsInteractiveUserSid).ToList();
            var errors = new List<Exception>();
            var changed = false;

            foreach (var sid in users)
            {
                try
                {
                    var current = hives.GetValue(sid, PolicySubKey, ValueName);
                    if (!backup.Any(e => SameSid(e.Sid, sid)))
                    {
                        backup.Add(BackupEntry.From(sid, backupLost && current is int v && v == Disabled ? null : current));
                        SaveBackup(backup); // before the first write to this hive
                    }

                    if (current is int value && value == Disabled)
                        continue;

                    hives.SetValue(sid, PolicySubKey, ValueName, Disabled);
                    changed = true;
                }
                catch (Exception ex) when (IsRegistryFailure(ex))
                {
                    errors.Add(ex);
                }
            }

            if (errors.Count > 0)
                throw new AggregateException("Could not set DisableTaskMgr for every signed-in user.", errors);
            return changed;
        }
    }

    /// <summary>
    /// Restores every loaded hive listed in the backup. Returns the number of users still pending (signed out).
    /// A corrupt backup is treated as "Sarim set it": DisableTaskMgr=1 is removed from loaded hives.
    /// </summary>
    public int Restore()
    {
        lock (_gate)
        {
            if (!HasPendingRestore)
                return 0;

            List<BackupEntry>? backup;
            try
            {
                backup = LoadBackup();
            }
            catch (JsonException)
            {
                backup = null;
            }

            var loaded = hives.GetLoadedHives().Where(IsInteractiveUserSid).ToList();
            if (backup is null)
            {
                foreach (var sid in loaded)
                    TryRun(() =>
                    {
                        if (hives.GetValue(sid, PolicySubKey, ValueName) is int v && v == Disabled)
                            hives.DeleteValue(sid, PolicySubKey, ValueName);
                    });
                File.Delete(backupFilePath);
                return 0;
            }

            var pending = new List<BackupEntry>();
            foreach (var entry in backup)
            {
                var isLoaded = loaded.Any(sid => SameSid(sid, entry.Sid));
                if (!isLoaded || !TryRun(() => RestoreEntry(entry)))
                    pending.Add(entry);
            }

            if (pending.Count == 0)
                File.Delete(backupFilePath);
            else if (pending.Count != backup.Count)
                SaveBackup(pending);

            return pending.Count;
        }
    }

    private void RestoreEntry(BackupEntry entry)
    {
        var original = entry.ToValue();
        if (original is null)
            hives.DeleteValue(entry.Sid, PolicySubKey, ValueName);
        else
            hives.SetValue(entry.Sid, PolicySubKey, ValueName, original);
    }

    private static bool TryRun(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (IsRegistryFailure(ex))
        {
            return false;
        }
    }

    // RegistrySymbolicLinkException is an IOException: a linked hive counts as a failed hive (Apply reports it,
    // Restore keeps its backup entry pending) and is never written through.
    private static bool IsRegistryFailure(Exception ex) =>
        ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException;

    private static bool SameSid(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <exception cref="JsonException">The backup file is corrupt.</exception>
    private List<BackupEntry>? LoadBackup()
    {
        var json = SafeFile.TryReadAllText(backupFilePath);
        return json is null ? null : JsonSerializer.Deserialize<List<BackupEntry>>(json) ?? [];
    }

    private void SaveBackup(List<BackupEntry> entries) =>
        SafeFile.WriteAllTextAtomic(backupFilePath, JsonSerializer.Serialize(entries));

    private sealed record BackupEntry(string Sid, string Kind, int? Dword, string? Text)
    {
        public static BackupEntry From(string sid, object? value) => value switch
        {
            null => new(sid, "absent", null, null),
            int i => new(sid, "dword", i, null),
            _ => new(sid, "string", null, value.ToString()),
        };

        public object? ToValue() => Kind switch
        {
            "dword" => Dword,
            "string" => Text,
            _ => null,
        };
    }

    [GeneratedRegex(@"^S-1-(5-21|12-1)(-\d+){4}$", RegexOptions.CultureInvariant)]
    private static partial Regex UserSidRegex();
}
