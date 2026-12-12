namespace FocusGuard.Core.Models;

public enum LogKind
{
    /// <summary>A site, page or app was blocked.</summary>
    Block,
    /// <summary>Something tried to bypass enforcement (hosts edited, extension missing, clock changed...).</summary>
    Tamper,
    /// <summary>Lock created/expired, service started, etc.</summary>
    System,
}

public sealed record LogEntry
{
    public long Id { get; init; }
    public DateTimeOffset TimestampUtc { get; init; }
    public LogKind Kind { get; init; }
    public required string Category { get; init; }
    public required string Detail { get; init; }
}
