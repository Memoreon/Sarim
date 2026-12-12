using FocusGuard.Core.Models;
using FocusGuard.Core.Rules;

namespace FocusGuard.Core.Tests.Rules;

public class RuleNormalizerTests
{
    [Theory]
    [InlineData("  https://WWW.YouTube.com/watch?v=1 ", "youtube.com")]
    [InlineData("reddit.com:443", "reddit.com")]
    [InlineData("example.com.", "example.com")]
    [InlineData("news.ycombinator.com", "news.ycombinator.com")]
    [InlineData("bücher.de", "xn--bcher-kva.de")]
    public void Domain_is_reduced_to_canonical_host(string input, string expected)
    {
        Assert.Equal(expected, RuleNormalizer.Normalize(RuleType.Domain, input));
    }

    [Theory]
    [InlineData("not a domain")]
    [InlineData("localhost")]
    [InlineData("bad_host!.com")]
    public void Invalid_domain_is_rejected(string input)
    {
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(RuleType.Domain, input));
    }

    [Theory]
    [InlineData("https://www.YouTube.com/Shorts/*", "youtube.com/shorts/*")]
    [InlineData("  reddit.com/r/all ", "reddit.com/r/all")]
    public void Url_pattern_drops_scheme_and_www_and_lowercases(string input, string expected)
    {
        Assert.Equal(expected, RuleNormalizer.Normalize(RuleType.UrlPattern, input));
    }

    [Theory]
    [InlineData(RuleType.UrlKeyword, "  Casino ", "casino")]
    [InlineData(RuleType.TitleKeyword, "Breaking NEWS", "breaking news")]
    public void Keywords_are_trimmed_and_lowercased(RuleType type, string input, string expected)
    {
        Assert.Equal(expected, RuleNormalizer.Normalize(type, input));
    }

    [Theory]
    [InlineData("Steam", "steam.exe")]
    [InlineData(@"C:\Games\Steam\Steam.EXE", "steam.exe")]
    [InlineData("discord.exe", "discord.exe")]
    public void Executable_name_is_bare_lowercase_exe(string input, string expected)
    {
        Assert.Equal(expected, RuleNormalizer.Normalize(RuleType.ExecutableName, input));
    }

    [Fact]
    public void Executable_path_is_fully_resolved_and_lowercased()
    {
        Assert.Equal(@"c:\games\steam.exe",
            RuleNormalizer.Normalize(RuleType.ExecutablePath, @"C:\Games\..\Games\Steam.exe"));
    }

    [Fact]
    public void Relative_executable_path_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(RuleType.ExecutablePath, "steam.exe"));
    }

    [Theory]
    [InlineData(RuleType.Domain)]
    [InlineData(RuleType.UrlPattern)]
    [InlineData(RuleType.UrlKeyword)]
    [InlineData(RuleType.TitleKeyword)]
    [InlineData(RuleType.ExecutableName)]
    [InlineData(RuleType.ExecutablePath)]
    public void Blank_value_is_rejected_for_every_type(RuleType type)
    {
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(type, "   "));
    }
}
