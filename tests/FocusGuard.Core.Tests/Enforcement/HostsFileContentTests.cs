using FocusGuard.Core.Enforcement;

namespace FocusGuard.Core.Tests.Enforcement;

public class HostsFileContentTests
{
    private const string Original =
        "# Copyright (c) Microsoft Corp.\r\n" +
        "127.0.0.1 localhost\r\n" +
        "10.0.0.5 nas.local\r\n";

    [Fact]
    public void Apply_appends_marked_block_and_preserves_existing_entries()
    {
        var result = HostsFileContent.Apply(Original, ["reddit.com"]);

        Assert.Equal(
            Original +
            "\r\n" +
            "# === FOCUSGUARD START ===\r\n" +
            "0.0.0.0 reddit.com\r\n" +
            "::1 reddit.com\r\n" +
            "0.0.0.0 www.reddit.com\r\n" +
            "::1 www.reddit.com\r\n" +
            "# === FOCUSGUARD END ===\r\n",
            result);
    }

    [Fact]
    public void Apply_replaces_previous_block_instead_of_adding_another()
    {
        var first = HostsFileContent.Apply(Original, ["reddit.com"]);

        var second = HostsFileContent.Apply(first, ["youtube.com"]);

        Assert.DoesNotContain("reddit.com", second);
        Assert.Contains("0.0.0.0 youtube.com", second);
        Assert.Single(second.Split(HostsFileContent.StartMarker)[1..]);
    }

    [Fact]
    public void Apply_is_idempotent()
    {
        var once = HostsFileContent.Apply(Original, ["reddit.com", "x.com"]);

        Assert.Equal(once, HostsFileContent.Apply(once, ["reddit.com", "x.com"]));
    }

    [Fact]
    public void Empty_domain_list_removes_block_and_restores_original()
    {
        var blocked = HostsFileContent.Apply(Original, ["reddit.com"]);

        Assert.Equal(Original, HostsFileContent.Apply(blocked, []));
    }

    [Fact]
    public void File_without_block_is_left_untouched_when_nothing_to_block()
    {
        const string noTrailingNewline = "127.0.0.1 localhost";

        Assert.Equal(noTrailingNewline, HostsFileContent.Apply(noTrailingNewline, []));
    }

    [Fact]
    public void LF_line_endings_are_preserved()
    {
        var result = HostsFileContent.Apply("127.0.0.1 localhost\n", ["reddit.com"]);

        Assert.DoesNotContain("\r\n", result);
        Assert.Contains("\n0.0.0.0 reddit.com\n", result);
    }

    [Fact]
    public void Empty_file_gets_block_without_leading_blank_line()
    {
        var result = HostsFileContent.Apply("", ["reddit.com"]);

        Assert.StartsWith(HostsFileContent.StartMarker, result);
    }

    [Fact]
    public void Unterminated_start_marker_does_not_delete_user_entries()
    {
        const string damaged =
            "127.0.0.1 localhost\r\n" +
            "# === FOCUSGUARD START ===\r\n" +
            "10.0.0.5 nas.local\r\n";

        Assert.Equal("127.0.0.1 localhost\r\n10.0.0.5 nas.local\r\n", HostsFileContent.Apply(damaged, []));
    }

    [Fact]
    public void Unsafe_domain_values_are_never_written()
    {
        var result = HostsFileContent.Apply("", ["evil.com\r\n1.2.3.4 bank.com", "has space.com", "ok.com"]);

        Assert.Contains("0.0.0.0 ok.com", result);
        Assert.DoesNotContain("bank.com", result);
        Assert.DoesNotContain("evil.com", result);
        Assert.DoesNotContain("space", result);
    }

    [Fact]
    public void Domains_are_lowercased_deduplicated_and_sorted()
    {
        var domains = HostsFileContent.ParseBlockedDomains(HostsFileContent.Apply("", ["b.com", "A.com", "B.COM"]));

        Assert.Equal(new[] { "a.com", "www.a.com", "b.com", "www.b.com" }, domains);
    }

    [Fact]
    public void Www_domains_do_not_get_a_second_www_prefix()
    {
        var result = HostsFileContent.Apply("", ["www.example.com"]);

        Assert.DoesNotContain("www.www.", result);
    }

    [Fact]
    public void ParseBlockedDomains_ignores_entries_outside_the_block()
    {
        var content = "0.0.0.0 ads.example.com\r\n" + HostsFileContent.Apply("", ["reddit.com"]);

        Assert.DoesNotContain("ads.example.com", HostsFileContent.ParseBlockedDomains(content));
    }

    [Fact]
    public void IsUpToDate_detects_tampering_with_block()
    {
        var applied = HostsFileContent.Apply(Original, ["reddit.com"]);
        var tampered = applied.Replace("0.0.0.0 reddit.com\r\n", "");

        Assert.True(HostsFileContent.IsUpToDate(applied, ["reddit.com"]));
        Assert.False(HostsFileContent.IsUpToDate(tampered, ["reddit.com"]));
    }
}
