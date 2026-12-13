using Sarim.Core.Enforcement;

namespace Sarim.Core.Tests.Enforcement;

public sealed class TaskManagerPolicyManagerTests : IDisposable
{
    private const string Alice = "S-1-5-21-1111111111-2222222222-3333333333-1001";
    private const string Bob = "S-1-5-21-1111111111-2222222222-3333333333-1002";
    private const string AzureUser = "S-1-12-1-111111111-222222222-333333333-444444444";
    private const string Sub = TaskManagerPolicyManager.PolicySubKey;
    private const string Value = TaskManagerPolicyManager.ValueName;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sarim-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeUserHives _hives = new();

    private string BackupPath => Path.Combine(_dir, "taskmgr-backup.json");
    private TaskManagerPolicyManager NewManager() => new(_hives, BackupPath);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData(Alice, true)]
    [InlineData(AzureUser, true)]
    [InlineData(".DEFAULT", false)]
    [InlineData("S-1-5-18", false)]
    [InlineData("S-1-5-19", false)]
    [InlineData("S-1-5-20", false)]
    [InlineData(Alice + "_Classes", false)]
    [InlineData("S-1-5-21-1-2", false)]
    public void Only_real_user_hives_are_targeted(string hive, bool expected) =>
        Assert.Equal(expected, TaskManagerPolicyManager.IsInteractiveUserSid(hive));

    [Fact]
    public void Apply_disables_task_manager_in_every_loaded_user_hive_and_nowhere_else()
    {
        _hives.Load(Alice, ".DEFAULT", "S-1-5-18", Alice + "_Classes", AzureUser);

        NewManager().Apply();

        Assert.Equal(1, _hives.Get(Alice, Sub, Value));
        Assert.Equal(1, _hives.Get(AzureUser, Sub, Value));
        Assert.Null(_hives.Get(".DEFAULT", Sub, Value));
        Assert.Null(_hives.Get("S-1-5-18", Sub, Value));
        Assert.Null(_hives.Get(Alice + "_Classes", Sub, Value));
    }

    [Fact]
    public void Backup_is_written_before_the_registry_is_touched()
    {
        _hives.Load(Alice);
        _hives.OnSet = () => Assert.True(File.Exists(BackupPath), "backup must exist before the first registry write");

        NewManager().Apply();
    }

    [Fact]
    public void Restore_puts_back_previous_values_and_deletes_absent_ones()
    {
        _hives.Load(Alice, Bob);
        _hives.Set(Bob, Sub, Value, 0);
        var manager = NewManager();
        manager.Apply();

        manager.Restore();

        Assert.Null(_hives.Get(Alice, Sub, Value));
        Assert.Equal(0, _hives.Get(Bob, Sub, Value));
        Assert.False(manager.HasPendingRestore);
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void Applying_again_keeps_the_original_backup()
    {
        _hives.Load(Alice);
        var manager = NewManager();
        manager.Apply();

        NewManager().Apply(); // e.g. after a service restart
        NewManager().Restore();

        Assert.Null(_hives.Get(Alice, Sub, Value));
    }

    [Fact]
    public void User_who_signs_in_during_the_lock_is_covered_and_restored()
    {
        _hives.Load(Alice);
        var manager = NewManager();
        manager.Apply();

        _hives.Load(Bob);
        _hives.Set(Bob, Sub, Value, 0);
        manager.Apply();
        Assert.Equal(1, _hives.Get(Bob, Sub, Value));

        manager.Restore();
        Assert.Equal(0, _hives.Get(Bob, Sub, Value));
    }

    [Fact]
    public void Apply_reports_and_repairs_a_value_changed_while_locked()
    {
        _hives.Load(Alice);
        var manager = NewManager();
        Assert.True(manager.Apply());
        Assert.False(manager.Apply());

        _hives.Set(Alice, Sub, Value, 0);

        Assert.True(manager.Apply());
        Assert.Equal(1, _hives.Get(Alice, Sub, Value));
    }

    [Fact]
    public void Signed_out_user_stays_pending_until_their_hive_loads_again()
    {
        _hives.Load(Alice, Bob);
        var manager = NewManager();
        manager.Apply();
        _hives.Unload(Bob); // Bob signed out: his NTUSER.DAT still holds DisableTaskMgr=1

        manager.Restore();
        Assert.Null(_hives.Get(Alice, Sub, Value));
        Assert.True(manager.HasPendingRestore);

        _hives.Reload(Bob);
        manager.Restore();

        Assert.Null(_hives.Get(Bob, Sub, Value));
        Assert.False(manager.HasPendingRestore);
    }

    [Fact]
    public void Corrupt_backup_still_clears_the_lock_instead_of_throwing()
    {
        _hives.Load(Alice);
        NewManager().Apply();
        File.WriteAllText(BackupPath, "{not json");

        NewManager().Restore();

        Assert.Null(_hives.Get(Alice, Sub, Value));
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void Nothing_is_written_when_no_user_is_signed_in()
    {
        _hives.Load(".DEFAULT", "S-1-5-18");
        var manager = NewManager();

        Assert.False(manager.Apply());
        Assert.False(manager.HasPendingRestore);
    }

    [Fact]
    public void Failing_hive_does_not_stop_the_others()
    {
        _hives.Load(Alice, Bob);
        _hives.FailingSid = Alice;

        var manager = NewManager();
        Assert.Throws<AggregateException>(() => manager.Apply());

        Assert.Equal(1, _hives.Get(Bob, Sub, Value));
    }

    [Fact]
    public void Symlinked_hive_is_reported_and_skipped_while_the_others_are_applied()
    {
        _hives.Load(Alice, Bob);
        _hives.LinkedSid = Alice;

        var error = Assert.Throws<AggregateException>(() => NewManager().Apply());

        Assert.IsType<RegistrySymbolicLinkException>(Assert.Single(error.InnerExceptions));
        Assert.Null(_hives.Get(Alice, Sub, Value));
        Assert.Equal(1, _hives.Get(Bob, Sub, Value));
    }

    [Fact]
    public void Symlinked_hive_stays_pending_on_restore_until_the_link_is_gone()
    {
        _hives.Load(Alice);
        var manager = NewManager();
        manager.Apply();

        _hives.LinkedSid = Alice;
        Assert.Equal(1, manager.Restore());
        Assert.True(manager.HasPendingRestore);

        _hives.LinkedSid = null;
        Assert.Equal(0, manager.Restore());
        Assert.Null(_hives.Get(Alice, Sub, Value));
    }

    private sealed class FakeUserHives : IUserHiveRegistry
    {
        private readonly HashSet<string> _loaded = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);
        public Action? OnSet { get; set; }
        public string? FailingSid { get; set; }
        public string? LinkedSid { get; set; }

        public void Load(params string[] sids) { foreach (var s in sids) _loaded.Add(s); }
        public void Unload(string sid) => _loaded.Remove(sid);
        public void Reload(string sid) => _loaded.Add(sid);

        public object? Get(string sid, string sub, string name) => _values.GetValueOrDefault($"{sid}\\{sub}\\{name}");
        public void Set(string sid, string sub, string name, object value) => _values[$"{sid}\\{sub}\\{name}"] = value;

        public IReadOnlyList<string> GetLoadedHives() => _loaded.ToList();

        public object? GetValue(string sid, string subKey, string valueName)
        {
            if (sid == LinkedSid) throw new RegistrySymbolicLinkException($@"HKEY_USERS\{sid}\{subKey}");
            if (!_loaded.Contains(sid)) throw new InvalidOperationException("hive not loaded");
            return Get(sid, subKey, valueName);
        }

        public void SetValue(string sid, string subKey, string valueName, object value)
        {
            if (sid == LinkedSid) throw new RegistrySymbolicLinkException($@"HKEY_USERS\{sid}\{subKey}");
            if (sid == FailingSid) throw new UnauthorizedAccessException("denied");
            if (!_loaded.Contains(sid)) throw new InvalidOperationException("hive not loaded");
            OnSet?.Invoke();
            Set(sid, subKey, valueName, value);
        }

        public void DeleteValue(string sid, string subKey, string valueName)
        {
            if (sid == LinkedSid) throw new RegistrySymbolicLinkException($@"HKEY_USERS\{sid}\{subKey}");
            if (!_loaded.Contains(sid)) throw new InvalidOperationException("hive not loaded");
            _values.Remove($"{sid}\\{subKey}\\{valueName}");
        }
    }
}
