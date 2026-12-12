namespace FocusGuard.Core.Models;

public enum RuleType
{
    /// <summary>Whole domain, enforced via the hosts file and the extension.</summary>
    Domain,
    /// <summary>Host + path prefix with optional <c>*</c> wildcards, e.g. <c>youtube.com/shorts/*</c>.</summary>
    UrlPattern,
    /// <summary>Substring anywhere in the URL.</summary>
    UrlKeyword,
    /// <summary>Substring of the page title.</summary>
    TitleKeyword,
    /// <summary>Process image name, e.g. <c>steam.exe</c>.</summary>
    ExecutableName,
    /// <summary>Fully-qualified process image path.</summary>
    ExecutablePath,
}

public sealed record BlockRule
{
    public long Id { get; init; }
    public long BlockListId { get; init; }
    public RuleType Type { get; init; }
    public required string Value { get; init; }
}

public sealed record BlockList
{
    public long Id { get; init; }
    public required string Name { get; init; }
    public bool Enabled { get; init; } = true;
    public DateTimeOffset CreatedUtc { get; init; }
    public IReadOnlyList<BlockRule> Rules { get; init; } = [];
}
