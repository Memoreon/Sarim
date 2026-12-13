using Sarim.Core.Models;
using Sarim.Core.Rules;

namespace Sarim.Core.Tests.Rules;

/// <summary>Phase 4: malformed, oversized or path-tricking input is refused before it reaches storage or the hosts file.</summary>
public class InputHardeningTests
{
    [Theory]
    [InlineData(RuleType.UrlKeyword, "bad\nvalue")]
    [InlineData(RuleType.TitleKeyword, "tab\u0000name")]
    [InlineData(RuleType.UrlPattern, "youtube.com/\rshorts")]
    [InlineData(RuleType.Domain, "reddit.com\n0.0.0.0 bank.com")]
    [InlineData(RuleType.ExecutableName, "steam\u0007.exe")]
    public void Control_characters_are_rejected(RuleType type, string value) =>
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(type, value));

    [Theory]
    [InlineData(RuleType.UrlKeyword)]
    [InlineData(RuleType.TitleKeyword)]
    public void Overlong_keywords_are_rejected(RuleType type) =>
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(type, new string('a', InputLimits.MaxKeywordLength + 1)));

    [Fact]
    public void Keyword_at_the_limit_is_accepted() =>
        Assert.Equal(InputLimits.MaxKeywordLength, RuleNormalizer.Normalize(RuleType.UrlKeyword, new string('a', InputLimits.MaxKeywordLength)).Length);

    [Fact]
    public void Overlong_url_pattern_is_rejected() =>
        Assert.Throws<ArgumentException>(() =>
            RuleNormalizer.Normalize(RuleType.UrlPattern, "example.com/" + new string('a', InputLimits.MaxRuleValueLength)));

    [Fact]
    public void Domain_longer_than_253_characters_is_rejected()
    {
        var label = new string('a', 63);
        var domain = string.Join('.', label, label, label, label, "com"); // 4*63 + 4 dots + 3 = 259

        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(RuleType.Domain, domain));
    }

    [Theory]
    [InlineData("foo<bar.exe")]
    [InlineData("a|b.exe")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("con.exe")]
    [InlineData("NUL")]
    [InlineData("lpt1.exe")]
    public void Invalid_executable_names_are_rejected(string value) =>
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(RuleType.ExecutableName, value));

    [Fact]
    public void Executable_name_drops_any_directory_part() =>
        Assert.Equal("steam.exe", RuleNormalizer.Normalize(RuleType.ExecutableName, @"..\..\evil\Steam.exe"));

    [Theory]
    [InlineData(@"\\?\C:\Games\game.exe")]
    [InlineData(@"\\.\pipe\Sarim_IPC_Pipe")]
    [InlineData(@"\\?\GLOBALROOT\Device\HarddiskVolume3\game.exe")]
    [InlineData(@"C:\Games\ga|me.exe")]
    [InlineData(@"C:\Games\")]
    [InlineData(@"C:\Games\con.exe")]
    public void Device_namespace_and_malformed_paths_are_rejected(string value) =>
        Assert.Throws<ArgumentException>(() => RuleNormalizer.Normalize(RuleType.ExecutablePath, value));

    [Fact]
    public void Path_traversal_segments_are_collapsed_before_storage() =>
        Assert.Equal(@"c:\windows\notepad.exe", RuleNormalizer.Normalize(RuleType.ExecutablePath, @"C:\Games\..\Windows\.\Notepad.exe"));

    [Fact]
    public void Unc_paths_are_still_allowed() =>
        Assert.Equal(@"\\server\share\app.exe", RuleNormalizer.Normalize(RuleType.ExecutablePath, @"\\Server\Share\App.exe"));

    [Fact]
    public void Overlong_path_is_rejected() =>
        Assert.Throws<ArgumentException>(() =>
            RuleNormalizer.Normalize(RuleType.ExecutablePath, @"C:\" + new string('a', InputLimits.MaxRuleValueLength) + ".exe"));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("line\nbreak")]
    [InlineData("nul\u0000char")]
    public void Display_names_must_be_printable_and_non_blank(string name) =>
        Assert.Throws<ArgumentException>(() => InputLimits.RequireDisplayName(name, "Blocklist"));

    [Fact]
    public void Display_names_have_a_length_limit()
    {
        Assert.Throws<ArgumentException>(() => InputLimits.RequireDisplayName(new string('x', InputLimits.MaxNameLength + 1), "Blocklist"));
        Assert.Equal("Social", InputLimits.RequireDisplayName("  Social  ", "Blocklist"));
    }

    [Theory]
    [InlineData("\u202A")] // LRE
    [InlineData("\u202B")] // RLE
    [InlineData("\u202C")] // PDF
    [InlineData("\u202D")] // LRO
    [InlineData("\u202E")] // RLO
    [InlineData("\u2066")] // LRI
    [InlineData("\u2067")] // RLI
    [InlineData("\u2068")] // FSI
    [InlineData("\u2069")] // PDI
    public void Display_names_reject_bidi_embedding_and_override_controls(string control)
    {
        // e.g. "Work\u202Egnp.exe" renders reversed and can disguise what a list or schedule really is.
        Assert.Throws<ArgumentException>(() => InputLimits.RequireDisplayName("Work" + control + "gnp.exe", "Blocklist"));
        Assert.True(InputLimits.HasBidiControlCharacters("a" + control));
    }

    [Fact]
    public void Arabic_display_names_are_accepted() =>
        Assert.Equal("التواصل الاجتماعي", InputLimits.RequireDisplayName("التواصل الاجتماعي", "Blocklist"));
}
