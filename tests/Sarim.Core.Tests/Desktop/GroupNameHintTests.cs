using Sarim.Core.Desktop;

namespace Sarim.Core.Tests.Desktop;

public class GroupNameHintTests
{
    [Theory]
    [InlineData("https://www.youtube.com")]
    [InlineData("http://reddit")]
    [InlineData("HTTPS://Example.org/path")]
    [InlineData("www.reddit")]
    [InlineData("WWW.Facebook")]
    [InlineData("reddit.com")]
    [InlineData("YouTube.COM")]
    [InlineData("youtube.com/shorts")]
    [InlineData("news.ycombinator.com")]
    [InlineData("bbc.co.uk")]
    [InlineData("twitch.tv")]
    [InlineData("x.com")]
    [InlineData("haraj.com.sa")]
    [InlineData("  instagram.com  ")]
    [InlineData("block x.com please")]
    [InlineData("reddit.com, x.com")]
    [InlineData("chess.com/play")]
    public void Web_addresses_are_flagged(string name) =>
        Assert.True(GroupNameHint.LooksLikeWebAddress(name));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Social")]
    [InlineData("Games")]
    [InlineData("Social, Games")]
    [InlineData("التواصل")]
    [InlineData("الألعاب والترفيه")]
    [InlineData("Games v1.2")]
    [InlineData("Mr. Robot")]
    [InlineData("Work stuff...")]
    [InlineData("steam.exe")]
    [InlineData("Dr.Who fans")]
    [InlineData("Study 9.30-11.00")]
    [InlineData("com")]
    [InlineData(".com")]
    [InlineData("Wwwhat")]
    public void Ordinary_group_names_are_not_flagged(string name) =>
        Assert.False(GroupNameHint.LooksLikeWebAddress(name));

    [Fact]
    public void Null_is_not_flagged() =>
        Assert.False(GroupNameHint.LooksLikeWebAddress(null));
}
