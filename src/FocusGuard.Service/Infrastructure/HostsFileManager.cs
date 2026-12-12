using System.Runtime.InteropServices;
using System.Text;
using FocusGuard.Core.Enforcement;

namespace FocusGuard.Service.Infrastructure;

public enum HostsUpdateResult { Unchanged, Updated, Failed }

/// <summary>
/// Reads and rewrites the hosts file through <see cref="HostsFileContent"/>, so only the
/// FocusGuard-marked block is ever changed. Writes are done in place (keeping the file's ACL),
/// retried when the file is briefly locked (antivirus, DNS client), and followed by a DNS cache flush.
/// </summary>
public sealed partial class HostsFileManager(string hostsPath, ILogger<HostsFileManager> logger, Func<bool>? flushDns = null)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Func<bool> _flushDns = flushDns ?? FlushSystemDnsCache;

    public static string DefaultPath => Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");

    public string HostsPath => hostsPath;

    public async Task<HostsUpdateResult> EnsureAsync(IReadOnlyCollection<string> domains, CancellationToken ct)
    {
        if (FocusGuard.Core.IO.SafeFile.IsReparsePoint(hostsPath))
        {
            logger.LogError("{Path} is a symbolic link or junction; refusing to write through it.", hostsPath);
            return HostsUpdateResult.Failed;
        }

        try
        {
            var current = await RetryAsync(() => ReadAsync(ct), ct);
            var desired = HostsFileContent.Apply(current, domains);
            if (string.Equals(current, desired, StringComparison.Ordinal))
                return HostsUpdateResult.Unchanged;

            await RetryAsync(async () => { await WriteAsync(desired, ct); return true; }, ct);

            if (!_flushDns())
                logger.LogDebug("DNS cache flush reported failure; Windows will pick up hosts changes on its own.");

            logger.LogInformation("Hosts file updated with {Count} blocked domain(s).", domains.Count);
            return HostsUpdateResult.Updated;
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogError(ex, "No permission to modify {Path}. The service must run as LocalSystem or Administrator.", hostsPath);
            return HostsUpdateResult.Failed;
        }
        catch (IOException ex)
        {
            logger.LogError(ex, "Could not update {Path} after {Attempts} attempts.", hostsPath, MaxAttempts);
            return HostsUpdateResult.Failed;
        }
    }

    private async Task<string> ReadAsync(CancellationToken ct)
    {
        if (!File.Exists(hostsPath))
            return "";

        await using var stream = new FileStream(hostsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(ct);
    }

    private async Task WriteAsync(string content, CancellationToken ct)
    {
        var exists = File.Exists(hostsPath);
        var attributes = exists ? File.GetAttributes(hostsPath) : FileAttributes.Normal;
        var wasReadOnly = attributes.HasFlag(FileAttributes.ReadOnly);

        if (wasReadOnly)
            File.SetAttributes(hostsPath, attributes & ~FileAttributes.ReadOnly);

        try
        {
            var bytes = Utf8NoBom.GetBytes(content);
            await using var stream = new FileStream(hostsPath, exists ? FileMode.Truncate : FileMode.CreateNew,
                FileAccess.Write, FileShare.Read);
            await stream.WriteAsync(bytes, ct);
            await stream.FlushAsync(ct);
        }
        finally
        {
            if (wasReadOnly)
                File.SetAttributes(hostsPath, File.GetAttributes(hostsPath) | FileAttributes.ReadOnly);
        }
    }

    private static async Task<T> RetryAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (IOException) when (attempt < MaxAttempts)
            {
                await Task.Delay(RetryDelay, ct);
            }
        }
    }

    private static bool FlushSystemDnsCache()
    {
        try { return DnsFlushResolverCache(); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [LibraryImport("dnsapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DnsFlushResolverCache();
}
