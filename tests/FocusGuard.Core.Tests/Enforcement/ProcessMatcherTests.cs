using FocusGuard.Core.Enforcement;

namespace FocusGuard.Core.Tests.Enforcement;

public class ProcessMatcherTests
{
    private readonly ProcessMatcher _matcher = new(["steam.exe"], [@"c:\games\game.exe"]);

    [Theory]
    [InlineData("Steam.exe")]
    [InlineData("STEAM.EXE")]
    [InlineData("steam")]
    public void Matches_executable_name_case_insensitively(string name)
    {
        Assert.True(_matcher.IsBlocked(new ProcessInfo(100, name, null)));
    }

    [Fact]
    public void Matches_full_path()
    {
        Assert.True(_matcher.IsBlocked(new ProcessInfo(100, "renamed.exe", @"C:\Games\Game.exe")));
    }

    [Fact]
    public void Unlisted_process_is_not_blocked()
    {
        Assert.False(_matcher.IsBlocked(new ProcessInfo(100, "notepad.exe", @"C:\Windows\notepad.exe")));
    }

    [Theory]
    [InlineData("explorer.exe")]
    [InlineData("svchost.exe")]
    [InlineData("csrss.exe")]
    [InlineData("winlogon.exe")]
    [InlineData("FocusGuard.Service.exe")]
    public void Protected_system_processes_are_never_blocked_even_if_listed(string name)
    {
        var matcher = new ProcessMatcher([name.ToLowerInvariant()], []);

        Assert.True(ProcessMatcher.IsProtected(name));
        Assert.False(matcher.IsBlocked(new ProcessInfo(100, name, null)));
    }
}
