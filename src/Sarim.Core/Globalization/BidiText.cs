namespace Sarim.Core.Globalization;

/// <summary>
/// Unicode bidi helpers for user-entered text placed inside localized sentences. A blocklist or schedule name
/// can be in either script; wrapped in First Strong Isolate … Pop Directional Isolate it takes its direction
/// from its own first strong letter and never reorders the digits and punctuation around it.
/// </summary>
public static class BidiText
{
    public const char LeftToRightIsolate = '⁦';
    public const char RightToLeftIsolate = '⁧';
    public const char FirstStrongIsolate = '⁨';
    public const char PopDirectionalIsolate = '⁩';

    /// <summary>
    /// The name between FSI and PDI. Bidi controls inside the name are dropped first, so a typed PDI or override
    /// can't end the isolate early; wrapping an already isolated name therefore gives the same text.
    /// </summary>
    public static string Isolate(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var clean = StripControls(name);
        return clean.Length == 0 ? "" : FirstStrongIsolate + clean + PopDirectionalIsolate;
    }

    /// <summary>Removes embeddings, overrides and isolates (U+202A–U+202E, U+2066–U+2069).</summary>
    public static string StripControls(string text)
    {
        if (!text.Any(IsControl)) return text;
        return string.Concat(text.Where(c => !IsControl(c)));
    }

    private static bool IsControl(char c) => c is >= '‪' and <= '‮' or >= '⁦' and <= '⁩';
}
