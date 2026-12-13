using Sarim.Core.Http;
using Sarim.Core.IO;
using Sarim.Service.Infrastructure;

namespace Sarim.Service.Http;

/// <summary>
/// The shared extension token in <c>auth.token</c>. Created when missing or malformed; re-read (at most every
/// 2 seconds, and only when the file's timestamp changes) so an administrator can rotate it without restarting the
/// service. A locked file (antivirus, backup software) never crashes startup: a temporary in-memory token is used and
/// the real one is adopted as soon as it can be read. A deleted or corrupted file is rewritten with the current token.
/// </summary>
public sealed class AuthTokenStore
{
    private const int MinimumLength = 43;
    private const int MaximumLength = 512;
    private static readonly long RefreshIntervalMs = 2_000;

    private readonly Func<long> _uptimeMs;
    private readonly Func<bool> _shouldHarden;
    private readonly object _gate = new();
    private string _token;
    private (DateTime WriteUtc, long Length)? _seenStamp;
    private long _lastRefreshMs;

    /// <param name="shouldHarden">
    /// Whether each rewrite re-grants BUILTIN\Users read on the file (defaults to running as LocalSystem, see
    /// <see cref="DataDirectorySecurity.ShouldHarden"/>). An atomic rewrite creates a new file that only inherits the
    /// data folder's rules, which give Users nothing, so without this the UI could no longer read the token.
    /// </param>
    public AuthTokenStore(string path, Func<long>? uptimeMs = null, int readAttempts = 5, TimeSpan? retryDelay = null,
        Func<bool>? shouldHarden = null)
    {
        Path = path;
        _shouldHarden = shouldHarden ?? DataDirectorySecurity.ShouldHarden;
        _uptimeMs = uptimeMs ?? (() => Environment.TickCount64);
        _lastRefreshMs = _uptimeMs();
        _token = LoadOrCreate(readAttempts, retryDelay ?? TimeSpan.FromMilliseconds(200));
    }

    public string Path { get; }

    /// <summary>Raised (outside any lock) when a rotated or late-readable token replaces the current one.</summary>
    public event Action<string>? TokenChanged;

    public string Token
    {
        get
        {
            string? changed = null;
            lock (_gate)
            {
                var now = _uptimeMs();
                if (now - _lastRefreshMs >= RefreshIntervalMs)
                {
                    _lastRefreshMs = now;
                    changed = Refresh();
                }
            }

            if (changed is not null)
                TokenChanged?.Invoke(changed);
            return _token;
        }
    }

    public static bool IsWellFormed(string? token) =>
        token is { Length: >= MinimumLength and <= MaximumLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private string LoadOrCreate(int attempts, TimeSpan retryDelay)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var existing = SafeFile.TryReadAllText(Path)?.Trim();
                if (IsWellFormed(existing))
                {
                    _seenStamp = Stamp();
                    return existing!;
                }

                var token = AuthToken.Generate();
                TryPersist(token);
                return token;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= attempts)
                    return AuthToken.Generate(); // temporary; Refresh() adopts the file once it is readable
                if (retryDelay > TimeSpan.Zero)
                    Thread.Sleep(retryDelay);
            }
        }
    }

    /// <returns>The new token when it changed, otherwise null.</returns>
    private string? Refresh()
    {
        try
        {
            if (!File.Exists(Path))
            {
                TryPersist(_token);
                return null;
            }

            var stamp = Stamp();
            if (stamp == _seenStamp)
                return null;

            var onDisk = SafeFile.TryReadAllText(Path)?.Trim();
            if (!IsWellFormed(onDisk))
            {
                TryPersist(_token); // corrupted or truncated: put the working token back
                return null;
            }

            _seenStamp = stamp;
            if (string.Equals(onDisk, _token, StringComparison.Ordinal))
                return null;

            _token = onDisk!;
            return _token;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // still locked; keep the current token and try again later
        }
    }

    private void TryPersist(string token)
    {
        try
        {
            SafeFile.WriteAllTextAtomic(Path, token);
            if (_shouldHarden())
                DataDirectorySecurity.GrantUsersRead(Path); // Allow-only; never a Deny entry
            _seenStamp = Stamp();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _seenStamp = null;
        }
    }

    private (DateTime, long)? Stamp()
    {
        var info = new FileInfo(Path);
        return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
    }
}
