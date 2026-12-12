using System.Text;

namespace FocusGuard.Core.IO;

/// <summary>
/// File helpers for state that FocusGuard.Service writes as LocalSystem. Writes go to a fresh temp file that is
/// then swapped in with a single rename, so a crash never leaves a half-written file and a link planted at the
/// temp or target name is replaced rather than followed (no writing through symlinks or hard links).
/// </summary>
public static class SafeFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteAllTextAtomic(string path, string content)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        var temp = full + ".tmp";
        File.Delete(temp); // removes a stale temp file or a planted link itself, never its target

        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(Utf8NoBom.GetBytes(content));
            stream.Flush(flushToDisk: true);
        }

        if (IsReparsePoint(full))
            File.Delete(full);

        File.Move(temp, full, overwrite: true); // MoveFileEx(REPLACE_EXISTING) replaces the directory entry
    }

    /// <summary>Reads a file that other processes may hold open. Returns null when it is missing or is a link.</summary>
    /// <exception cref="IOException">The file exists but is locked (e.g. by antivirus).</exception>
    public static string? TryReadAllText(string path)
    {
        if (!File.Exists(path) || IsReparsePoint(path))
            return null;

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.Exists(path) || Directory.Exists(path))
                   && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
