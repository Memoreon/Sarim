using FocusGuard.Core.Data;
using FocusGuard.Core.Models;
using Microsoft.Data.Sqlite;

namespace FocusGuard.Core.Tests.Data;

public class BlockListRepositoryTests : DatabaseTestBase
{
    private BlockListRepository Repo => new(Db);

    [Fact]
    public async Task Created_blocklist_can_be_read_back()
    {
        var created = await Repo.CreateAsync("  Social  ");

        var read = await Repo.GetAsync(created.Id);

        Assert.NotNull(read);
        Assert.Equal("Social", read.Name);
        Assert.True(read.Enabled);
        Assert.Empty(read.Rules);
    }

    [Fact]
    public async Task Blank_name_is_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Repo.CreateAsync("  "));
    }

    [Fact]
    public async Task Duplicate_name_is_rejected()
    {
        await Repo.CreateAsync("Social");

        await Assert.ThrowsAsync<SqliteException>(() => Repo.CreateAsync("Social"));
    }

    [Fact]
    public async Task Missing_blocklist_returns_null()
    {
        Assert.Null(await Repo.GetAsync(12345));
    }

    [Fact]
    public async Task Rules_are_stored_normalized()
    {
        var list = await Repo.CreateAsync("Social");

        await Repo.AddRuleAsync(list.Id, RuleType.Domain, "https://www.Reddit.com/r/all");
        await Repo.AddRuleAsync(list.Id, RuleType.ExecutableName, "Steam");

        var rules = (await Repo.GetAsync(list.Id))!.Rules;
        Assert.Contains(rules, r => r.Type == RuleType.Domain && r.Value == "reddit.com");
        Assert.Contains(rules, r => r.Type == RuleType.ExecutableName && r.Value == "steam.exe");
    }

    [Fact]
    public async Task Adding_duplicate_rule_returns_existing_rule()
    {
        var list = await Repo.CreateAsync("Social");

        var first = await Repo.AddRuleAsync(list.Id, RuleType.Domain, "reddit.com");
        var second = await Repo.AddRuleAsync(list.Id, RuleType.Domain, "WWW.REDDIT.COM");

        Assert.Equal(first.Id, second.Id);
        Assert.Single((await Repo.GetAsync(list.Id))!.Rules);
    }

    [Fact]
    public async Task Rule_can_be_removed()
    {
        var list = await Repo.CreateAsync("Social");
        var rule = await Repo.AddRuleAsync(list.Id, RuleType.UrlKeyword, "casino");

        Assert.True(await Repo.RemoveRuleAsync(rule.Id));
        Assert.Empty((await Repo.GetAsync(list.Id))!.Rules);
    }

    [Fact]
    public async Task GetRule_returns_rule_with_its_list_or_null()
    {
        var list = await Repo.CreateAsync("Social");
        var rule = await Repo.AddRuleAsync(list.Id, RuleType.Domain, "reddit.com");

        Assert.Equal(rule, await Repo.GetRuleAsync(rule.Id));
        Assert.Null(await Repo.GetRuleAsync(999));
    }

    [Fact]
    public async Task Rename_and_disable_are_persisted()
    {
        var list = await Repo.CreateAsync("Social");

        Assert.True(await Repo.RenameAsync(list.Id, "Social Media"));
        Assert.True(await Repo.SetEnabledAsync(list.Id, false));

        var read = (await Repo.GetAsync(list.Id))!;
        Assert.Equal("Social Media", read.Name);
        Assert.False(read.Enabled);
    }

    [Fact]
    public async Task Deleting_blocklist_removes_its_rules()
    {
        var keep = await Repo.CreateAsync("Keep");
        var drop = await Repo.CreateAsync("Drop");
        await Repo.AddRuleAsync(keep.Id, RuleType.Domain, "a.com");
        await Repo.AddRuleAsync(drop.Id, RuleType.Domain, "b.com");

        Assert.True(await Repo.DeleteAsync(drop.Id));

        var all = await Repo.GetAllAsync();
        var remaining = Assert.Single(all);
        Assert.Equal("Keep", remaining.Name);
        Assert.Equal("a.com", Assert.Single(remaining.Rules).Value);
        Assert.Equal(1L, await CountRulesAsync());
    }

    private async Task<long> CountRulesAsync()
    {
        await using var conn = await Db.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM block_rules";
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
