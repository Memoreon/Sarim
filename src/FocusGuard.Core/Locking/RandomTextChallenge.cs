using System.Security.Cryptography;
using System.Text;

namespace FocusGuard.Core.Locking;

/// <summary>
/// Random strings the user must type (no copy/paste) to end a Random-Text lock early.
/// Challenges are generated fresh per unlock attempt and kept in service memory only.
/// </summary>
public static class RandomTextChallenge
{
    public const int MinLength = 40;
    public const int MaxLength = 80;

    // Excludes visually ambiguous characters: 0 O 1 l I
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public static string Generate(int length)
    {
        if (length is < MinLength or > MaxLength)
            throw new ArgumentOutOfRangeException(nameof(length), length, $"Length must be between {MinLength} and {MaxLength}.");

        return RandomNumberGenerator.GetString(Alphabet, length);
    }

    public static bool Matches(string expected, string? typed) =>
        typed is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(typed));
}
