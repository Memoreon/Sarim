namespace Sarim.Core.Globalization;

/// <summary>
/// Unicode bidi helpers for user-entered text placed inside localized sentences. A blocklist or schedule name
/// can be in either script; it must never reorder the digits and punctuation of the sentence around it
/// (an Arabic name in "Blocks {0}, 40 hours a week" would otherwise pull ", 40" into its right-to-left run).
/// </summary>
public static class BidiText
{
    public const char LeftToRightMark = '\u200E';
    public const char RightToLeftMark = '\u200F';
    public const char ArabicLetterMark = '\u061C';
    public const char LeftToRightIsolate = '\u2066';
    public const char RightToLeftIsolate = '\u2067';
    public const char FirstStrongIsolate = '\u2068';
    public const char PopDirectionalIsolate = '\u2069';

    /// <summary>
    /// The name as an isolated island: FSI name PDI, so the name takes its direction from its own first strong
    /// letter, with a mark of the sentence's direction on each side (LRM in an English sentence, RLM in an
    /// Arabic one). The marks are what WPF honours: its text engine predates isolates and ignores FSI/PDI, but a
    /// strong mark after the name keeps the following digits and punctuation in the sentence's own run.
    /// Bidi controls inside the name are dropped first, so a typed PDI or override can't escape the island and
    /// isolating an already isolated name gives the same text.
    /// </summary>
    public static string Isolate(string? name, bool rightToLeftContext = false)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var clean = StripControls(name);
        if (clean.Length == 0) return "";
        var mark = rightToLeftContext ? RightToLeftMark : LeftToRightMark;
        return string.Concat(mark.ToString(), FirstStrongIsolate.ToString(), clean, PopDirectionalIsolate.ToString(), mark.ToString());
    }

    /// <summary>Removes marks, embeddings, overrides and isolates (U+061C, U+200E/F, U+202A–U+202E, U+2066–U+2069).</summary>
    public static string StripControls(string text)
    {
        if (!text.Any(IsControl)) return text;
        return string.Concat(text.Where(c => !IsControl(c)));
    }

    private static bool IsControl(char c) =>
        c is ArabicLetterMark or LeftToRightMark or RightToLeftMark or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';
}
