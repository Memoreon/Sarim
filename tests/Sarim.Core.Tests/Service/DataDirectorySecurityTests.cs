using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Logging.Abstractions;
using Sarim.Service.Infrastructure;

namespace Sarim.Core.Tests.Service;

/// <summary>
/// Runs <see cref="DataDirectorySecurity.Harden"/> against a temp folder as the (non-SYSTEM) test user. The test user
/// is passed as an extra full-control principal so the folder can still be cleaned up afterwards.
/// </summary>
public sealed class DataDirectorySecurityTests : IDisposable
{
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);
    private static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);
    private static readonly SecurityIdentifier Me = WindowsIdentity.GetCurrent().User!;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sarim-tests", Guid.NewGuid().ToString("N"));
    private string DataDir => Path.Combine(_root, "data");
    private string Outside => Path.Combine(_root, "outside");

    public void Dispose()
    {
        if (!Directory.Exists(_root)) return;
        foreach (var dir in Directory.EnumerateDirectories(_root, "*", SearchOption.AllDirectories).Reverse())
            if (new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint))
                Directory.Delete(dir);
        Directory.Delete(_root, recursive: true);
    }

    private void Harden(params string[] userReadable) =>
        DataDirectorySecurity.Harden(DataDir, userReadable, NullLogger.Instance, additionalFullControl: Me);

    private static void CreateJunction(string link, string target)
    {
        Directory.CreateDirectory(target);
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!;
        p.WaitForExit();
        Assert.True(new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint), "junction was not created");
    }

    private static List<FileSystemAccessRule> Rules(FileSystemSecurity security) =>
        security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().ToList();

    private static void AssertNoDenyAces(FileSystemSecurity security) =>
        Assert.DoesNotContain(Rules(security), r => r.AccessControlType == AccessControlType.Deny);

    private static void AddExplicitRule(FileSystemInfo entry, SecurityIdentifier sid, FileSystemRights rights)
    {
        if (entry is DirectoryInfo d)
        {
            var s = d.GetAccessControl();
            s.AddAccessRule(new FileSystemAccessRule(sid, rights, AccessControlType.Allow));
            d.SetAccessControl(s);
        }
        else if (entry is FileInfo f)
        {
            var s = f.GetAccessControl();
            s.AddAccessRule(new FileSystemAccessRule(sid, rights, AccessControlType.Allow));
            f.SetAccessControl(s);
        }
    }

    [Fact]
    public void Creates_folder_with_protected_allow_only_acl()
    {
        Harden();

        var security = new DirectoryInfo(DataDir).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);
        AssertNoDenyAces(security);
        var rules = Rules(security);
        Assert.All(rules, r => Assert.False(r.IsInherited));
        Assert.Contains(rules, r => r.IdentityReference.Equals(System) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        Assert.Contains(rules, r => r.IdentityReference.Equals(Administrators) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        var users = Assert.Single(rules, r => r.IdentityReference.Equals(Users));
        Assert.Equal(InheritanceFlags.None, users.InheritanceFlags); // list this folder only
        Assert.False(users.FileSystemRights.HasFlag(FileSystemRights.WriteData));
        Assert.False(users.FileSystemRights.HasFlag(FileSystemRights.CreateDirectories));
        Assert.False(users.FileSystemRights.HasFlag(FileSystemRights.Delete));
    }

    [Fact]
    public void Junction_at_data_folder_is_replaced_and_its_target_is_untouched()
    {
        CreateJunction(DataDir, Outside);
        File.WriteAllText(Path.Combine(Outside, "victim.txt"), "keep");
        var before = new DirectoryInfo(Outside).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        Harden();

        Assert.False(new DirectoryInfo(DataDir).Attributes.HasFlag(FileAttributes.ReparsePoint));
        Assert.True(new DirectoryInfo(DataDir).GetAccessControl().AreAccessRulesProtected);
        Assert.Equal("keep", File.ReadAllText(Path.Combine(Outside, "victim.txt")));
        Assert.Equal(before, new DirectoryInfo(Outside).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
    }

    [Fact]
    public void Junctions_inside_the_folder_are_removed_without_touching_their_targets()
    {
        Directory.CreateDirectory(Path.Combine(DataDir, "sub"));
        CreateJunction(Path.Combine(DataDir, "link"), Outside);
        CreateJunction(Path.Combine(DataDir, "sub", "nested-link"), Outside);
        File.WriteAllText(Path.Combine(Outside, "victim.txt"), "keep");
        var before = new DirectoryInfo(Outside).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        var victimBefore = new FileInfo(Path.Combine(Outside, "victim.txt")).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        Harden();

        Assert.False(Directory.Exists(Path.Combine(DataDir, "link")));
        Assert.False(Directory.Exists(Path.Combine(DataDir, "sub", "nested-link")));
        Assert.True(Directory.Exists(Path.Combine(DataDir, "sub")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(Outside, "victim.txt")));
        Assert.Equal(before, new DirectoryInfo(Outside).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
        Assert.Equal(victimBefore, new FileInfo(Path.Combine(Outside, "victim.txt")).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
    }

    [Fact]
    public void Hard_linked_files_are_removed_without_touching_the_other_name()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(Outside);
        var victim = Path.Combine(Outside, "victim.txt");
        File.WriteAllText(victim, "keep");
        var link = Path.Combine(DataDir, "linked.txt");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /H \"{link}\" \"{victim}\"") { CreateNoWindow = true, UseShellExecute = false })!)
            p.WaitForExit();
        Assert.True(File.Exists(link), "hard link was not created");
        var victimBefore = new FileInfo(victim).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        Harden();

        Assert.False(File.Exists(link));
        Assert.Equal("keep", File.ReadAllText(victim));
        Assert.Equal(victimBefore, new FileInfo(victim).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
    }

    [Fact]
    public void Children_are_reset_recursively_to_inherited_rules()
    {
        var sub = Directory.CreateDirectory(Path.Combine(DataDir, "sub", "deeper"));
        var file = new FileInfo(Path.Combine(sub.FullName, "planted.db"));
        File.WriteAllText(file.FullName, "x");
        var top = new FileInfo(Path.Combine(DataDir, "sarim.db"));
        File.WriteAllText(top.FullName, "x");
        foreach (var entry in new FileSystemInfo[] { top, file, sub, sub.Parent! })
            AddExplicitRule(entry, Everyone, FileSystemRights.FullControl);

        Harden();

        foreach (var entry in new FileSystemInfo[] { top, file, sub, sub.Parent! })
        {
            entry.Refresh();
            FileSystemSecurity security = entry is DirectoryInfo d ? d.GetAccessControl() : ((FileInfo)entry).GetAccessControl();
            Assert.False(security.AreAccessRulesProtected, entry.FullName);
            AssertNoDenyAces(security);
            var rules = Rules(security);
            Assert.DoesNotContain(rules, r => r.IdentityReference.Equals(Everyone));
            Assert.DoesNotContain(rules, r => r.IdentityReference.Equals(Users)); // Users' ACE is this-folder-only
            Assert.All(rules, r => Assert.True(r.IsInherited, $"{entry.FullName}: {r.IdentityReference}"));
            Assert.Contains(rules, r => r.IdentityReference.Equals(System) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));
            Assert.Contains(rules, r => r.IdentityReference.Equals(Administrators) && r.FileSystemRights.HasFlag(FileSystemRights.FullControl));
        }
    }

    [Fact]
    public void User_readable_files_get_users_read_only()
    {
        Directory.CreateDirectory(DataDir);
        var token = Path.Combine(DataDir, "auth.token");
        File.WriteAllText(token, "x");

        Harden(token);

        var security = new FileInfo(token).GetAccessControl();
        AssertNoDenyAces(security);
        var users = Assert.Single(Rules(security), r => r.IdentityReference.Equals(Users));
        Assert.False(users.IsInherited);
        Assert.Equal(FileSystemRights.Read | FileSystemRights.Synchronize, users.FileSystemRights | FileSystemRights.Synchronize);
    }

    [Fact]
    public void Grant_users_read_keeps_inherited_rules_and_adds_no_deny()
    {
        Harden();
        var token = Path.Combine(DataDir, "auth.token");
        File.WriteAllText(token, "x");

        DataDirectorySecurity.GrantUsersRead(token);

        var rules = Rules(new FileInfo(token).GetAccessControl());
        Assert.DoesNotContain(rules, r => r.AccessControlType == AccessControlType.Deny);
        Assert.Contains(rules, r => r.IdentityReference.Equals(Users) && !r.IsInherited && r.FileSystemRights.HasFlag(FileSystemRights.Read));
        Assert.Contains(rules, r => r.IdentityReference.Equals(System) && r.IsInherited);
    }

    [Fact]
    public void Grant_users_read_refuses_a_link()
    {
        Directory.CreateDirectory(DataDir);
        CreateJunction(Path.Combine(DataDir, "auth.token"), Outside);
        var before = new DirectoryInfo(Outside).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        Assert.ThrowsAny<IOException>(() => DataDirectorySecurity.GrantUsersRead(Path.Combine(DataDir, "auth.token")));
        Assert.Equal(before, new DirectoryInfo(Outside).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
    }
}
