using System.Text;
using System.Text.RegularExpressions;

namespace FocusGuard.Core.Enforcement;

/// <summary>
/// Pure text transformation of the Windows hosts file. FocusGuard only ever touches lines between
/// <see cref="StartMarker"/> and <see cref="EndMarker"/>; everything else is preserved byte-for-byte
/// (apart from trailing blank lines directly before our block).
/// </summary>
public static partial class HostsFileContent
{
    public const string StartMarker = "# === FOCUSGUARD START ===";
    public const string EndMarker = "# === FOCUSGUARD END ===";

    private const string Ipv4Sink = "0.0.0.0";
    private const string Ipv6Sink = "::1";

    /// <summary>Returns <paramref name="original"/> with the FocusGuard block replaced by one for <paramref name="domains"/>
    /// (or removed when empty). Invalid domain strings are dropped so nothing can inject extra hosts lines.</summary>
    public static string Apply(string original, IEnumerable<string> domains)
    {
        var safeDomains = domains
            .Select(d => d.Trim().ToLowerInvariant())
            .Where(IsSafeDomain)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        var newline = DetectNewline(original);
        var lines = SplitLines(original);
        var hadMarkers = lines.Any(IsMarker);

        if (!hadMarkers && safeDomains.Count == 0)
            return original;

        var kept = RemoveFocusGuardRegions(lines);
        while (kept.Count > 0 && kept[^1].Trim().Length == 0)
            kept.RemoveAt(kept.Count - 1);

        var sb = new StringBuilder();
        foreach (var line in kept)
            sb.Append(line).Append(newline);

        if (safeDomains.Count > 0)
        {
            if (kept.Count > 0)
                sb.Append(newline);

            sb.Append(StartMarker).Append(newline);
            foreach (var domain in safeDomains)
            {
                AppendHost(sb, domain, newline);
                if (!domain.StartsWith("www.", StringComparison.Ordinal))
                    AppendHost(sb, "www." + domain, newline);
            }
            sb.Append(EndMarker).Append(newline);
        }

        return sb.ToString();
    }

    /// <summary>Host names currently listed inside the FocusGuard block, in file order.</summary>
    public static IReadOnlyList<string> ParseBlockedDomains(string content)
    {
        var result = new List<string>();
        var inside = false;

        foreach (var line in SplitLines(content))
        {
            var trimmed = line.Trim();
            if (trimmed == StartMarker) { inside = true; continue; }
            if (trimmed == EndMarker) { inside = false; continue; }
            if (!inside || trimmed.Length == 0 || trimmed.StartsWith('#')) continue;

            var parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && !result.Contains(parts[1]))
                result.Add(parts[1]);
        }

        return result;
    }

    public static bool IsUpToDate(string content, IEnumerable<string> domains) =>
        string.Equals(Apply(content, domains), content, StringComparison.Ordinal);

    private static void AppendHost(StringBuilder sb, string host, string newline)
    {
        sb.Append(Ipv4Sink).Append(' ').Append(host).Append(newline);
        sb.Append(Ipv6Sink).Append(' ').Append(host).Append(newline);
    }

    /// <summary>
    /// Drops START…END regions. A START without a matching END only loses the marker line itself,
    /// so a damaged file never causes user entries to be deleted. Stray END markers are dropped.
    /// </summary>
    private static List<string> RemoveFocusGuardRegions(List<string> lines)
    {
        var kept = new List<string>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed == StartMarker)
            {
                var end = lines.FindIndex(i + 1, l => l.Trim() == EndMarker);
                if (end >= 0)
                    i = end;
                continue;
            }
            if (trimmed == EndMarker)
                continue;

            kept.Add(lines[i]);
        }
        return kept;
    }

    private static bool IsMarker(string line)
    {
        var t = line.Trim();
        return t == StartMarker || t == EndMarker;
    }

    private static string DetectNewline(string content) =>
        content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n"
        : content.Contains('\n') ? "\n"
        : "\r\n";

    private static List<string> SplitLines(string content)
    {
        if (content.Length == 0)
            return [];

        var lines = content.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (content.EndsWith('\n'))
            lines.RemoveAt(lines.Count - 1); // trailing newline doesn't start a new line
        return lines;
    }

    private static bool IsSafeDomain(string domain) =>
        domain.Length is > 0 and <= 253 && domain.Contains('.') && SafeDomainRegex().IsMatch(domain);

    [GeneratedRegex(@"^(?!-)[a-z0-9-]{1,63}(?<!-)(\.(?!-)[a-z0-9-]{1,63}(?<!-))+$")]
    private static partial Regex SafeDomainRegex();
}
