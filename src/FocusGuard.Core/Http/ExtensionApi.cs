using FocusGuard.Core.Ipc;

namespace FocusGuard.Core.Http;

/// <summary>Routes served by FocusGuard.Service on <see cref="FocusGuardConstants.HttpBaseUrl"/>.</summary>
public static class ExtensionApiRoutes
{
    public const string Rules = "/api/rules";         // GET  -> ExtensionRulesResponse
    public const string Heartbeat = "/api/heartbeat"; // POST HeartbeatRequest -> HeartbeatResponse
}

public sealed record ExtensionRulesResponse(
    bool WebBlockActive,
    IReadOnlyList<string> Domains,
    IReadOnlyList<string> UrlPatterns,
    IReadOnlyList<string> UrlKeywords,
    IReadOnlyList<string> TitleKeywords,
    IReadOnlyList<LockSummary> ActiveLocks,
    DateTimeOffset ServerTimeUtc,
    int PollIntervalMs = FocusGuardConstants.ExtensionPollIntervalMs,
    int HeartbeatTimeoutMs = FocusGuardConstants.ExtensionHeartbeatTimeoutMs);

public sealed record HeartbeatRequest(
    string Browser,
    string ExtensionVersion,
    bool IncognitoAllowed,
    string? InstanceId = null);

/// <param name="Accepted">False when the heartbeat does not count towards the browser watchdog.</param>
/// <param name="Rejection">Why it was not accepted, so the extension can tell the user what to fix.</param>
public sealed record HeartbeatResponse(
    bool Accepted,
    DateTimeOffset ServerTimeUtc,
    int HeartbeatTimeoutMs = FocusGuardConstants.ExtensionHeartbeatTimeoutMs,
    HeartbeatRejection? Rejection = null);

public enum HeartbeatRejection
{
    /// <summary>The extension may not run in Incognito/InPrivate windows, so it cannot vouch for them.</summary>
    IncognitoAccessRequired,
}

/// <summary>Shared secret written to <see cref="FocusGuardPaths.AuthTokenPath"/> and sent by the extension.</summary>
public static class AuthToken
{
    /// <summary>256 random bits, base64url-encoded (43 chars, safe in headers and files).</summary>
    public static string Generate() =>
        System.Buffers.Text.Base64Url.EncodeToString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    public static bool Matches(string expected, string? provided) =>
        !string.IsNullOrEmpty(provided) &&
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected),
            System.Text.Encoding.UTF8.GetBytes(provided));
}
