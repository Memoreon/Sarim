namespace Sarim.Core.Desktop;

/// <summary>
/// Spots a website typed where a blocklist group name belongs ("youtube.com" in "Group name"), so the UI can remind
/// the user that sites are added inside the group next. Advisory only: the name is still accepted.
/// </summary>
public static class GroupNameHint
{
    // Common and regional (Gulf/Arab) top-level domains. Deliberately a short list: "Dr.Who" or "Games v1.2" must not
    // trip the hint, so an unknown last label never counts.
    private static readonly HashSet<string> KnownTopLevelDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "com", "net", "org", "io", "co", "tv", "gg", "app", "dev", "me", "info", "edu", "gov", "biz", "xyz", "ai",
        "ly", "to", "fm", "be", "us", "uk", "ca", "de", "fr", "es", "it", "nl", "ru", "jp", "cn", "kr", "in", "au",
        "br", "tr", "sa", "ae", "eg", "kw", "qa", "bh", "om", "jo", "site", "online", "store", "shop", "live", "blog",
        "news", "tech", "club", "fun",
    };

    private static readonly char[] Separators = [' ', '\t', '\r', '\n', ',', ';', '،', '؛'];

    public static bool LooksLikeWebAddress(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (name.Contains("://", StringComparison.Ordinal)) return true;

        foreach (var raw in name.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim('.', ':', '!', '?', '(', ')', '"', '\'');
            if (token.Length == 0) continue;
            if (token.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && token.Length > 4) return true;
            if (IsDomain(token)) return true;
        }
        return false;
    }

    /// <summary>"host.tld" optionally followed by a path, where every label is letters, digits or '-'.</summary>
    private static bool IsDomain(string token)
    {
        var slash = token.IndexOf('/');
        var host = slash >= 0 ? token[..slash] : token;
        var labels = host.Split('.');
        if (labels.Length < 2) return false;
        foreach (var label in labels)
            if (label.Length == 0 || !label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
        return KnownTopLevelDomains.Contains(labels[^1]);
    }
}
