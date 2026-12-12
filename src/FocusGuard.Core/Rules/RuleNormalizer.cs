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

        return type switch
        {
            RuleType.Domain => NormalizeDomain(trimmed),
            RuleType.UrlPattern => NormalizeUrlPattern(trimmed),
            RuleType.UrlKeyword or RuleType.TitleKeyword => trimmed.ToLowerInvariant(),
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

        if (!host.Contains('.') || !DomainRegex().IsMatch(host))
            throw new ArgumentException($"'{input}' is not a valid domain.", nameof(input));

        return host;
    }

    private static string NormalizeUrlPattern(string input) =>
        StripWww(StripScheme(input).ToLowerInvariant());

    private static string NormalizeExecutableName(string input)
    {
        var name = Path.GetFileName(input).ToLowerInvariant();
        if (name.Length == 0)
            throw new ArgumentException($"'{input}' is not a valid executable name.", nameof(input));
        return Path.HasExtension(name) ? name : name + ".exe";
    }

    private static string NormalizeExecutablePath(string input)
    {
        if (!Path.IsPathFullyQualified(input))
            throw new ArgumentException($"'{input}' must be a full path such as C:\\Games\\game.exe.", nameof(input));
        return Path.GetFullPath(input).ToLowerInvariant();
    }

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
