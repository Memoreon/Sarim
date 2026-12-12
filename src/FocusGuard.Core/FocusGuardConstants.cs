namespace FocusGuard.Core;

public static class FocusGuardConstants
{
    public const string ServiceName = "FocusGuard";
    public const string GuardianServiceName = "FocusGuardGuardian";

    public const string PipeName = "FocusGuard_IPC_Pipe";
    public const int HttpPort = 41927;
    public const string HttpBaseUrl = "http://127.0.0.1:41927";

    /// <summary>Header the browser extension sends with the shared token from <see cref="FocusGuardPaths.AuthTokenPath"/>.</summary>
    public const string AuthHeaderName = "X-FocusGuard-Token";

    public const int ExtensionPollIntervalMs = 2000;
    public const int ExtensionHeartbeatTimeoutMs = 6000;

    /// <summary>
    /// Fixed Chromium extension ID, derived from the public key in the extension's manifest.json "key".
    /// The matching private key lives in the git-ignored .keys/ folder.
    /// </summary>
    public const string ExtensionId = "nchhojnakfljknoeapdbdifkhlfbekee";
}

public static class FocusGuardPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FocusGuard");

    public static string DatabasePath => Path.Combine(DataDirectory, "focusguard.db");
    public static string AuthTokenPath => Path.Combine(DataDirectory, "auth.token");

    /// <summary>Last known lock state for scripts; see <see cref="Locking.LockStateMarker"/>.</summary>
    public static string LockStatePath => Path.Combine(DataDirectory, "lock-state.json");

    /// <summary>When this file exists, destructive enforcement is disabled (see CLAUDE.md §4).</summary>
    public static string DevBypassFlagPath => Path.Combine(DataDirectory, "DEV_BYPASS.flag");
}
