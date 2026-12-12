using System.Globalization;
using System.Text.RegularExpressions;
using FocusGuard.Core.Models;

namespace FocusGuard.Core.Rules;

/// <summary>Canonicalizes user-entered rule values so storage, matching and de-duplication agree.</summary>
public static partial class RuleNormalizer
{
    private static readonly IdnMapping Idn = new();

    public static string Normalize(RuleType type, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Rule value cannot be blank.", nameof(value));
        if (InputLimits.HasControlCharacters(trimmed))
            throw new ArgumentException("Rule value contains invalid characters.", nameof(value));
        if (trimmed.Length > InputLimits.MaxRuleValueLength)
            throw new ArgumentException($"Rule value cannot be longer than {InputLimits.MaxRuleValueLength} characters.", nameof(value));

        return type switch
        {
            RuleType.Domain => NormalizeDomain(trimmed),
            RuleType.UrlPattern => NormalizeUrlPattern(trimmed),
            RuleType.UrlKeyword or RuleType.TitleKeyword => NormalizeKeyword(trimmed),
            RuleType.ExecutableName => NormalizeExecutableName(trimmed),
            RuleType.ExecutablePath => NormalizeExecutablePath(trimmed),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown rule type."),
        };
    }

    private static string NormalizeDomain(string input)
    {
        var host = StripScheme(input);
        var cut = host.IndexOfAny(['/', '?', '#']);
        if (cut >= 0) host = host[..cut];

        var port = host.LastIndexOf(':');
        if (port >= 0) host = host[..port];

        host = StripWww(host.TrimEnd('.').ToLowerInvariant());

        try
        {
            host = Idn.GetAscii(host);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException($"'{input}' is not a valid domain.", nameof(input));
        }

        if (host.Length > InputLimits.MaxDomainLength || !host.Contains('.') || !DomainRegex().IsMatch(host))
            throw new ArgumentException($"'{input}' is not a valid domain.", nameof(input));

        return host;
    }

    private static string NormalizeKeyword(string input)
    {
        if (input.Length > InputLimits.MaxKeywordLength)
            throw new ArgumentException($"Keywords cannot be longer than {InputLimits.MaxKeywordLength} characters.", nameof(input));
        return input.ToLowerInvariant();
    }

    private static string NormalizeUrlPattern(string input) =>
        StripWww(StripScheme(input).ToLowerInvariant());

    private static string NormalizeExecutableName(string input)
    {
        var name = Path.GetFileName(input.Replace('/', '\\')).ToLowerInvariant();
        if (!IsValidFileName(name))
            throw new ArgumentException($"'{input}' is not a valid executable name.", nameof(input));
        return Path.HasExtension(name) ? name : name + ".exe";
    }

    /// <summary>
    /// Full DOS or UNC path, compared against QueryFullProcessImageName output. Device-namespace forms
    /// (\\?\, \\.\, GLOBALROOT) are refused: they never match a process image and can smuggle odd paths.
    /// ".." segments are collapsed so a path can't pretend to be somewhere it isn't.
    /// </summary>
    private static string NormalizeExecutablePath(string input)
    {
        var path = input.Replace('/', '\\');
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal) ||
            path.StartsWith(@"\??\", StringComparison.Ordinal))
            throw new ArgumentException($"'{input}' must be a normal path such as C:\\Games\\game.exe.", nameof(input));
        if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            throw new ArgumentException($"'{input}' must be a full path such as C:\\Games\\game.exe.", nameof(input));

        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException($"'{input}' is not a valid path.", nameof(input), ex);
        }

        // Drive-relative colons ("C:\\a:b.exe" = alternate data stream) are not executable images.
        if (full.IndexOf(':', 2) >= 0 || !IsValidFileName(Path.GetFileName(full)))
            throw new ArgumentException($"'{input}' must end with a file name such as game.exe.", nameof(input));

        return full.ToLowerInvariant();
    }

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    private static bool IsValidFileName(string name) =>
        name.Length is > 0 and <= 255
        && name.Trim('.').Length > 0
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !ReservedDeviceNames.Contains(Path.GetFileNameWithoutExtension(name));

    private static string StripScheme(string s)
    {
        var idx = s.IndexOf("://", StringComparison.Ordinal);
        return idx >= 0 ? s[(idx + 3)..] : s;
    }

    private static string StripWww(string s) =>
        s.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? s[4..] : s;

    [GeneratedRegex(@"^(?!-)[a-z0-9-]{1,63}(?<!-)(\.(?!-)[a-z0-9-]{1,63}(?<!-))+$")]
    private static partial Regex DomainRegex();
}
