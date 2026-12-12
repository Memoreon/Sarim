namespace FocusGuard.UI.Services;

/// <summary>The one-word session state shown in status pills, the pane footer and the tray.</summary>
public enum SessionState
{
    Connecting,
    Offline,
    Ready,
    Protected,
    Locked,
}

public static class SessionStates
{
    public static SessionState From(StatusMonitor monitor) => monitor.Status switch
    {
        null when !monitor.HasPolled => SessionState.Connecting,
        null => SessionState.Offline,
        { AnyLockEnforcing: true } => SessionState.Locked,
        { WebBlockActive: true } => SessionState.Protected,
        _ => SessionState.Ready,
    };

    /// <summary>Dictionary key of the state's label (جاهز للتركيز / الحماية نشطة / القفل الصارم مُفعّل …).</summary>
    public static string LabelKey(this SessionState state) => state switch
    {
        SessionState.Connecting => "Status.Connecting",
        SessionState.Offline => "Status.Offline",
        SessionState.Locked => "Status.Locked",
        SessionState.Protected => "Status.Protected",
        _ => "Status.Ready",
    };

    /// <summary>Theme keys for the pill: tinted surface, dot/icon colour, label colour.</summary>
    public static (string Surface, string Accent, string Text) PillBrushKeys(this SessionState state) => state switch
    {
        SessionState.Locked => ("StrictLockBadgeSurfaceBrush", "StrictLockBrush", "StrictLockBadgeTextBrush"),
        SessionState.Protected => ("SuccessBadgeSurfaceBrush", "BrandPrimaryBrush", "SuccessBadgeTextBrush"),
        SessionState.Ready => ("HeritageLavenderBadgeSurfaceBrush", "HeritageLavenderBrush", "HeritageLavenderBrush"),
        SessionState.Offline => ("WarningBadgeSurfaceBrush", "WarningBrush", "WarningBadgeTextBrush"),
        _ => ("SurfaceSubtleBrush", "TextFillColorTertiaryBrush", "TextFillColorSecondaryBrush"),
    };
}
