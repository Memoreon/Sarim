using FocusGuard.Core.Locking;

namespace FocusGuard.Core.Tests.Locking;

public class RandomTextChallengeTests
{
    [Theory]
    [InlineData(40)]
    [InlineData(50)]
    [InlineData(80)]
    public void Generate_produces_requested_length(int length)
    {
        Assert.Equal(length, RandomTextChallenge.Generate(length).Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(39)]
    [InlineData(81)]
    public void Generate_rejects_lengths_outside_range(int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RandomTextChallenge.Generate(length));
    }

    [Fact]
    public void Generate_avoids_visually_ambiguous_characters()
    {
        var text = string.Concat(Enumerable.Range(0, 50).Select(_ => RandomTextChallenge.Generate(80)));

        Assert.DoesNotContain(text, c => "0O1lI".Contains(c));
        Assert.All(text, c => Assert.True(char.IsAsciiLetterOrDigit(c)));
    }

    [Fact]
    public void Generate_is_random()
    {
        Assert.NotEqual(RandomTextChallenge.Generate(50), RandomTextChallenge.Generate(50));
    }

    [Fact]
    public void Matches_requires_exact_case_sensitive_text()
    {
        Assert.True(RandomTextChallenge.Matches("AbcDef", "AbcDef"));
        Assert.False(RandomTextChallenge.Matches("AbcDef", "abcdef"));
        Assert.False(RandomTextChallenge.Matches("AbcDef", "AbcDe"));
        Assert.False(RandomTextChallenge.Matches("AbcDef", null));
    }
}
