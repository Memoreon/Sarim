namespace FocusGuard.Core.Rules;

/// <summary>Size and character limits for everything the UI can send over the pipe.</summary>
public static class InputLimits
{
    public const int MaxNameLength = 100;
    public const int MaxKeywordLength = 200;
    public const int MaxRuleValueLength = 2048;
    public const int MaxDomainLength = 253;

    /// <summary>Trims and validates a blocklist or schedule name. Any script (Arabic included) is fine; control characters are not.</summary>
    public static string RequireDisplayName(string? name, string what)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw new ArgumentException($"{what} name cannot be blank.", nameof(name));
        if (trimmed.Length > MaxNameLength)
            throw new ArgumentException($"{what} name cannot be longer than {MaxNameLength} characters.", nameof(name));
        if (HasControlCharacters(trimmed))
            throw new ArgumentException($"{what} name contains invalid characters.", nameof(name));
        return trimmed;
    }

    public static bool HasControlCharacters(string value) => value.Any(char.IsControl);
}
