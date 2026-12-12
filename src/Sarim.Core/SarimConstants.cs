namespace Sarim.Core;

public static class SarimConstants
{
    public const string ServiceName = "Sarim";
    public const string GuardianServiceName = "SarimGuardian";

    public const string PipeName = "Sarim_IPC_Pipe";
    public const int HttpPort = 41927;
    public const string HttpBaseUrl = "http://127.0.0.1:41927";

    /// <summary>Header the browser extension sends with the shared token from <see cref="SarimPaths.AuthTokenPath"/>.</summary>
    public const string AuthHeaderName = "X-Sarim-Token";

    public const int ExtensionPollIntervalMs = 2000;
    public const int ExtensionHeartbeatTimeoutMs = 6000;

    /// <summary>
    /// Fixed Chromium extension ID, derived from the public key in the extension's manifest.json "key".
    /// The matching private key lives in the git-ignored .keys/ folder.
    /// </summary>
    public const string ExtensionId = "nchhojnakfljknoeapdbdifkhlfbekee";
}

public static class SarimPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sarim");

    public static string DatabasePath => Path.Combine(DataDirectory, "sarim.db");
    public static string AuthTokenPath => Path.Combine(DataDirectory, "auth.token");

    /// <summary>Last known lock state for scripts; see <see cref="Locking.LockStateMarker"/>.</summary>
    public static string LockStatePath => Path.Combine(DataDirectory, "lock-state.json");

    /// <summary>When this file exists, destructive enforcement is disabled (see CLAUDE.md §4).</summary>
    public static string DevBypassFlagPath => Path.Combine(DataDirectory, "DEV_BYPASS.flag");
}
