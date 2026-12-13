using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Sarim.Service.Infrastructure;

/// <summary>
/// Locks down <c>%ProgramData%\Sarim</c> when the service runs as LocalSystem, matching what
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
/// <para>
/// Everything is done through handles opened with <c>FILE_FLAG_OPEN_REPARSE_POINT</c>: the reparse-point and
/// hard-link checks are made on the very object whose DACL is then written with <c>SetKernelObjectSecurity</c>, so a junction,
/// symlink or hard link a user planted (or swapped in between a check and a use) is never followed. Such links are
/// deleted by handle, which removes the link itself and never its target.
/// </para>
/// </summary>
public static partial class DataDirectorySecurity
{
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    public static bool ShouldHarden() => WindowsIdentity.GetCurrent().IsSystem;

    /// <param name="additionalFullControl">
    /// Extra principal given inheritable Full control on the folder. Only for tests, which run as a standard user and
    /// must be able to clean up; the service passes null.
    /// </param>
    /// <exception cref="IOException">The folder could not be secured (startup must not continue).</exception>
    public static void Harden(string dataDirectory, IEnumerable<string> userReadableFiles, ILogger logger,
        SecurityIdentifier? additionalFullControl = null)
    {
        var root = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar);
        Directory.CreateDirectory(Path.GetDirectoryName(root)!); // %ProgramData% itself; the data folder is created below
        using var opened = OpenOrCreateRealDirectory(root, logger);

        IReadOnlyList<SecurityIdentifier> fullControl = additionalFullControl is null
            ? [System, Administrators]
            : [System, Administrators, additionalFullControl];
        var acl = new RawAcl(GenericAcl.AclRevision, fullControl.Count + 1);
        foreach (var sid in fullControl)
            Add(acl, sid, FullControlMask, AceFlags.ContainerInherit | AceFlags.ObjectInherit);
        Add(acl, Users, (int)FileSystemRights.ReadAndExecute, AceFlags.None); // list this folder only
        ApplyDacl(opened, acl, protect: true, logger, root);

        var readable = new HashSet<string>(userReadableFiles.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var failures = new List<Exception>();
        HardenChildren(root, FinalPath(opened.Handle), fullControl, readable, logger, failures);
        if (failures.Count > 0)
            throw new IOException($"Could not secure {failures.Count} item(s) in {root}.", new AggregateException(failures));
    }

    /// <summary>
    /// Gives BUILTIN\Users read (Allow only) on one file in the data folder, keeping the rules it inherits and dropping
    /// any other explicit entry. Used after <c>auth.token</c> is rewritten atomically: the new file only inherits the
    /// folder's rules, which give Users nothing.
    /// </summary>
    /// <exception cref="IOException">The path is a link, a directory or a hard-linked file, or the ACL could not be set.</exception>
    public static void GrantUsersRead(string path)
    {
        var full = Path.GetFullPath(path);
        using var opened = OpenNoFollow(full, WriteDac);
        var info = Info(opened.Handle, full);
        if ((info.Attributes & (FileAttributeReparsePoint | FileAttributeDirectory)) != 0 || info.NumberOfLinks > 1)
            throw new IOException($"{full} is not a plain file; refusing to change its permissions.");

        var current = ReadDacl(opened.Handle, full);
        var acl = new RawAcl(GenericAcl.AclRevision, (current?.Count ?? 0) + 1);
        Add(acl, Users, (int)FileSystemRights.Read, AceFlags.None);
        if (current is not null)
            foreach (var ace in current)
                if ((ace.AceFlags & AceFlags.Inherited) != 0)
                    acl.InsertAce(acl.Count, ace);
        SetDacl(opened.Handle, acl, protect: false, owner: null, full);
    }

    private static OpenedHandle OpenOrCreateRealDirectory(string root, ILogger logger)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (!CreateDirectoryW(root, 0))
            {
                var error = Marshal.GetLastPInvokeError();
                if (error != ErrorAlreadyExists)
                    throw Failure(error, $"Could not create {root}");
            }

            var opened = OpenNoFollow(root, WriteDac | WriteOwner);
            var info = Info(opened.Handle, root);
            if ((info.Attributes & FileAttributeReparsePoint) != 0)
            {
                logger.LogWarning("{Path} was a junction/symlink (possible redirection attack); replacing it with a real folder.", root);
                opened.Handle.Dispose();
                DeleteLink(root, info);
                continue;
            }
            if ((info.Attributes & FileAttributeDirectory) == 0)
            {
                opened.Handle.Dispose();
                throw new IOException($"{root} exists but is not a directory.");
            }
            return opened;
        }
        throw new IOException($"{root} kept turning back into a link; refusing to secure it.");
    }

    private static void HardenChildren(string directory, string directoryFinalPath, IReadOnlyList<SecurityIdentifier> fullControl,
        HashSet<string> readable, ILogger logger, List<Exception> failures)
    {
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(directory).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failures.Add(ex);
            return;
        }

        foreach (var path in entries)
        {
            try
            {
                HardenChild(path, directoryFinalPath, fullControl, readable, logger, failures);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
            {
                logger.LogWarning(ex, "Could not secure {Path}.", path);
                failures.Add(ex);
            }
        }
    }

    private static void HardenChild(string path, string parentFinalPath, IReadOnlyList<SecurityIdentifier> fullControl,
        HashSet<string> readable, ILogger logger, List<Exception> failures)
    {
        FileInfoByHandle info;
        bool isDirectory;
        string finalPath;
        using (var opened = OpenNoFollow(path, WriteDac | WriteOwner))
        {
            info = Info(opened.Handle, path);
            finalPath = FinalPath(opened.Handle);
            isDirectory = (info.Attributes & FileAttributeDirectory) != 0;

            // The entry must still be a direct child of the folder we enumerated (no swapped-in parent).
            var expected = parentFinalPath + Path.DirectorySeparatorChar + Path.GetFileName(path);
            if (!string.Equals(finalPath, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"{path} resolved to {finalPath}; refusing to change its permissions.");

            var isLink = (info.Attributes & FileAttributeReparsePoint) != 0;
            var isHardLinked = !isDirectory && info.NumberOfLinks > 1;
            if (!isLink && !isHardLinked)
            {
                // Only the folder's inherited rules (plus Users read where allowed): anything a user added is dropped.
                var acl = new RawAcl(GenericAcl.AclRevision, fullControl.Count + 1);
                if (!isDirectory && readable.Contains(path))
                    Add(acl, Users, (int)FileSystemRights.Read, AceFlags.None);
                foreach (var sid in fullControl)
                    Add(acl, sid, FullControlMask,
                        AceFlags.Inherited | (isDirectory ? AceFlags.ContainerInherit | AceFlags.ObjectInherit : AceFlags.None));
                ApplyDacl(opened, acl, protect: false, logger, path);
            }
            else
            {
                logger.LogWarning("Removing {Kind} {Path} from the data folder.", isLink ? "link" : "hard link", path);
            }
        }

        if ((info.Attributes & FileAttributeReparsePoint) != 0 || (!isDirectory && info.NumberOfLinks > 1))
            DeleteLink(path, info);
        else if (isDirectory)
            HardenChildren(path, finalPath, fullControl, readable, logger, failures);
    }

    /// <summary>Deletes the link at <paramref name="path"/> by handle, after checking it is still the object we inspected.</summary>
    private static void DeleteLink(string path, FileInfoByHandle expected)
    {
        using var opened = OpenNoFollow(path, Delete);
        var info = Info(opened.Handle, path);
        if (info.VolumeSerialNumber != expected.VolumeSerialNumber || info.FileIndexHigh != expected.FileIndexHigh
            || info.FileIndexLow != expected.FileIndexLow)
            throw new IOException($"{path} changed while it was being removed.");

        var disposition = new FileDispositionInfo { DeleteFile = 1 };
        if (!SetFileInformationByHandle(opened.Handle, FileDispositionInfoClass, ref disposition, (uint)Marshal.SizeOf<FileDispositionInfo>()))
            throw Failure(Marshal.GetLastPInvokeError(), $"Could not remove link {path}");
    }

    /// <summary>Applies the DACL with Administrators as owner, or the DACL alone when ownership can't be taken.</summary>
    private static void ApplyDacl(OpenedHandle opened, RawAcl acl, bool protect, ILogger logger, string path)
    {
        if (opened.CanWriteOwner)
        {
            try
            {
                SetDacl(opened.Handle, acl, protect, Administrators, path);
                return;
            }
            catch (UnauthorizedAccessException ex)
            {
                logger.LogDebug(ex, "Could not take ownership of {Path}; applying the access rules only.", path);
            }
        }
        SetDacl(opened.Handle, acl, protect, owner: null, path);
    }

    /// <summary>
    /// Writes the security descriptor to this one object with <c>SetKernelObjectSecurity</c>. Unlike
    /// <c>SetSecurityInfo</c> it never walks into existing children to propagate inheritable entries, which would
    /// rewrite the ACL of a hard link's target (or anything else planted inside) before it had been checked.
    /// Inherited entries are therefore written explicitly, marked as inherited.
    /// </summary>
    private static unsafe void SetDacl(SafeFileHandle handle, RawAcl acl, bool protect, SecurityIdentifier? owner, string path)
    {
        // On the protected folder, AUTO_INHERIT_REQ makes the kernel keep SE_DACL_AUTO_INHERITED, so files created
        // later (database, WAL, auth.token) get entries flagged as inherited. It is not used on unprotected objects,
        // where the kernel would keep their old inherited entries instead of the ones written here.
        var control = ControlFlags.DiscretionaryAclPresent | ControlFlags.DiscretionaryAclAutoInherited
                      | (protect ? ControlFlags.DiscretionaryAclProtected | ControlFlags.DiscretionaryAclAutoInheritRequired : ControlFlags.None);
        var descriptor = new RawSecurityDescriptor(control, owner, group: null, systemAcl: null, acl);
        var bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);

        var info = DaclSecurityInformation | (owner is null ? 0 : OwnerSecurityInformation);
        bool ok;
        fixed (byte* p = bytes)
            ok = SetKernelObjectSecurity(handle, info, p);
        if (!ok)
            throw Failure(Marshal.GetLastPInvokeError(), $"Could not set permissions on {path}");
    }

    private static unsafe RawAcl? ReadDacl(SafeFileHandle handle, string path)
    {
        var buffer = new byte[512];
        while (true)
        {
            bool ok;
            uint needed;
            fixed (byte* p = buffer)
                ok = GetKernelObjectSecurity(handle, DaclSecurityInformation, p, (uint)buffer.Length, out needed);
            if (ok)
                return new RawSecurityDescriptor(buffer, 0).DiscretionaryAcl;
            var error = Marshal.GetLastPInvokeError();
            if (error != ErrorInsufficientBuffer || needed <= buffer.Length)
                throw Failure(error, $"Could not read permissions on {path}");
            buffer = new byte[needed];
        }
    }

    private static void Add(RawAcl acl, SecurityIdentifier sid, int mask, AceFlags flags) =>
        acl.InsertAce(acl.Count, new CommonAce(flags, AceQualifier.AccessAllowed, mask, sid, isCallback: false, opaque: null));

    private readonly record struct OpenedHandle(SafeFileHandle Handle, bool CanWriteOwner) : IDisposable
    {
        public void Dispose() => Handle.Dispose();
    }

    /// <summary>Opens the object itself (never a link's target), retrying without WRITE_OWNER when it is refused.</summary>
    private static OpenedHandle OpenNoFollow(string path, uint access)
    {
        const uint flags = FileFlagBackupSemantics | FileFlagOpenReparsePoint;
        const uint share = FileShareRead | FileShareWrite | FileShareDelete;
        var baseAccess = access | ReadControl | FileReadAttributes;

        var handle = CreateFileW(path, baseAccess, share, 0, OpenExisting, flags, 0);
        if (!handle.IsInvalid)
            return new OpenedHandle(handle, (access & WriteOwner) != 0);

        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        if (error == ErrorAccessDenied && (access & WriteOwner) != 0)
        {
            handle = CreateFileW(path, baseAccess & ~WriteOwner, share, 0, OpenExisting, flags, 0);
            if (!handle.IsInvalid)
                return new OpenedHandle(handle, false);
            error = Marshal.GetLastPInvokeError();
            handle.Dispose();
        }
        throw Failure(error, $"Could not open {path}");
    }

    private static FileInfoByHandle Info(SafeFileHandle handle, string path) =>
        GetFileInformationByHandle(handle, out var info) ? info : throw Failure(Marshal.GetLastPInvokeError(), $"Could not inspect {path}");

    private static unsafe string FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[1024];
        while (true)
        {
            uint length;
            fixed (char* p = buffer)
                length = GetFinalPathNameByHandleW(handle, p, (uint)buffer.Length, 0);
            if (length == 0)
                throw Failure(Marshal.GetLastPInvokeError(), "Could not resolve a path");
            if (length < buffer.Length)
                return new string(buffer, 0, (int)length).TrimEnd(Path.DirectorySeparatorChar);
            buffer = new char[length + 1];
        }
    }

    private static Exception Failure(int error, string message)
    {
        var inner = new Win32Exception(error);
        return error is ErrorAccessDenied or ErrorInvalidOwner or ErrorPrivilegeNotHeld
            ? new UnauthorizedAccessException($"{message}: {inner.Message}", inner)
            : new IOException($"{message}: {inner.Message}", inner);
    }

    private const int ErrorAccessDenied = 5;
    private const int ErrorAlreadyExists = 183;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorInvalidOwner = 1307;
    private const int ErrorPrivilegeNotHeld = 1314;

    private const uint Delete = 0x00010000;
    private const uint ReadControl = 0x00020000;
    private const uint WriteDac = 0x00040000;
    private const uint WriteOwner = 0x00080000;
    private const uint FileReadAttributes = 0x0080;
    private const uint FileShareRead = 0x1, FileShareWrite = 0x2, FileShareDelete = 0x4;
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileFlagOpenReparsePoint = 0x00200000;
    private const uint FileAttributeDirectory = 0x10;
    private const uint FileAttributeReparsePoint = 0x400;
    private const int FileDispositionInfoClass = 4;

    private const int FullControlMask = (int)FileSystemRights.FullControl;
    private const uint OwnerSecurityInformation = 0x1;
    private const uint DaclSecurityInformation = 0x4;

    [StructLayout(LayoutKind.Sequential, Pack = 4)] // BY_HANDLE_FILE_INFORMATION: 52 bytes, FILETIMEs are 4-byte aligned
    private struct FileInfoByHandle
    {
        public uint Attributes;
        public long CreationTime, LastAccessTime, LastWriteTime; // FILETIMEs (two DWORDs each, 4-byte aligned)
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileDispositionInfo
    {
        public byte DeleteFile;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateDirectoryW(string path, nint security);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfoByHandle info);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref FileDispositionInfo info, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static unsafe partial uint GetFinalPathNameByHandleW(SafeFileHandle handle, char* buffer, uint length, uint flags);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetKernelObjectSecurity(SafeFileHandle handle, uint securityInfo, byte* descriptor);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetKernelObjectSecurity(SafeFileHandle handle, uint securityInfo, byte* descriptor,
        uint length, out uint needed);
}
