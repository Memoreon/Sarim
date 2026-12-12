using System.Security.AccessControl;
using System.Security.Principal;

namespace FocusGuard.Service.Infrastructure;

/// <summary>
/// Locks down <c>%ProgramData%\FocusGuard</c> when the service runs as LocalSystem, matching what
/// scripts/install-service.ps1 applies:
/// <list type="bullet">
/// <item>Inheritance from C:\ProgramData is cut (it lets every user create files and folders there).</item>
/// <item>SYSTEM and Administrators: Full control, inherited by everything inside.</item>
/// <item>Users: list/traverse this folder only, plus read on <c>auth.token</c> (the UI shows it for pairing). No write,
/// delete or create rights anywhere, so a standard account can't delete the database, plant DEV_BYPASS.flag or
/// pre-create files as links.</item>
/// </list>
/// No Deny entries are used on purpose: BUILTIN\Users also contains Administrators and SYSTEM, so "Deny Users write"
/// would lock out the service itself. Leaving rights out of a protected DACL denies them for standard users.
/// The folder is also checked for junctions, which a user could have created before the first start.
/// </summary>
public static class DataDirectorySecurity
{
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    public static bool ShouldHarden() => WindowsIdentity.GetCurrent().IsSystem;

    public static void Harden(string dataDirectory, IEnumerable<string> userReadableFiles, ILogger logger)
    {
        var dir = new DirectoryInfo(dataDirectory);
        if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            logger.LogWarning("{Path} was a junction/symlink (possible redirection attack); replacing it with a real folder.", dataDirectory);
            Directory.Delete(dataDirectory); // removes the link itself, never its target
        }
        Directory.CreateDirectory(dataDirectory);
        dir.Refresh();

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(System, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(Administrators, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.ReadAndExecute,
            InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow)); // this folder only
        SetWithAdministratorsOwner(security, s => dir.SetAccessControl(s), logger, dataDirectory);

        var readable = new HashSet<string>(userReadableFiles.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in dir.EnumerateFileSystemInfos())
        {
            try
            {
                ResetChild(entry, readable.Contains(entry.FullName), logger);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                logger.LogWarning(ex, "Could not reset permissions on {Path}.", entry.FullName);
            }
        }
    }

    /// <summary>Removes explicit ACEs (anything a user added) so only the folder's inherited rules apply.</summary>
    private static void ResetChild(FileSystemInfo entry, bool userReadable, ILogger logger)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            logger.LogWarning("Removing link {Path} from the data folder.", entry.FullName);
            if (entry is DirectoryInfo d) d.Delete(); else entry.Delete();
            return;
        }

        if (entry is FileInfo file)
        {
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: false, preserveInheritance: true);
            if (userReadable)
                security.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.Read, AccessControlType.Allow));
            SetWithAdministratorsOwner(security, s => file.SetAccessControl(s), logger, file.FullName);
        }
        else if (entry is DirectoryInfo sub)
        {
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: false, preserveInheritance: true);
            SetWithAdministratorsOwner(security, s => sub.SetAccessControl(s), logger, sub.FullName);
        }
    }

    private static void SetWithAdministratorsOwner<T>(T security, Action<T> apply, ILogger logger, string path) where T : FileSystemSecurity
    {
        try
        {
            security.SetOwner(Administrators);
            apply(security);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or PrivilegeNotHeldException)
        {
            logger.LogDebug(ex, "Could not take ownership of {Path}; applying the access rules only.", path);
            var withoutOwner = (T)Activator.CreateInstance(typeof(T))!;
            withoutOwner.SetSecurityDescriptorBinaryForm(security.GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
            apply(withoutOwner);
        }
    }
}
