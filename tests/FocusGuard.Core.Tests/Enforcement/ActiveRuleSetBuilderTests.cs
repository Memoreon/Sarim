using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;

namespace FocusGuard.Core.Tests.Enforcement;

public class ActiveRuleSetBuilderTests
{
    private static readonly DateTime MondayTen = new(2026, 12, 14, 10, 0, 0); // Monday

    private static BlockList List(long id, bool enabled, params (RuleType Type, string Value)[] rules) => new()
    {
        Id = id,
        Name = $"List {id}",
        Enabled = enabled,
        Rules = rules.Select((r, i) => new BlockRule { Id = id * 100 + i, BlockListId = id, Type = r.Type, Value = r.Value }).ToList(),
    };

    private static Schedule MondayMorning(long listId, bool enabled = true) => new()
    {
        Id = 1, Name = "Mornings", BlockListId = listId, Enabled = enabled,
        Windows = [new TimeWindow(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(12, 0))],
    };

    private static LockEvaluation Enforcing(LockType type, long? listId) =>
        new(new LockRecord { Id = 1, Type = type, BlockListId = listId }, IsEnforcing: true, Remaining: null);

    [Fact]
    public void Enabled_list_contributes_its_rules()
    {
        var rules = ActiveRuleSetBuilder.Build(
            [List(1, true, (RuleType.Domain, "reddit.com"), (RuleType.ExecutableName, "steam.exe"))], [], [], MondayTen);

        Assert.Equal(new[] { "reddit.com" }, rules.Domains);
        Assert.Equal(new[] { "steam.exe" }, rules.ExecutableNames);
        Assert.Equal(new long[] { 1 }, rules.ActiveBlockListIds);
        Assert.True(rules.WebBlockActive);
        Assert.True(rules.AppBlockActive);
    }

    [Fact]
    public void Disabled_list_without_schedule_or_lock_is_ignored()
    {
        var rules = ActiveRuleSetBuilder.Build([List(1, false, (RuleType.Domain, "reddit.com"))], [], [], MondayTen);

        Assert.Empty(rules.Domains);
        Assert.False(rules.WebBlockActive);
        Assert.False(rules.AppBlockActive);
    }

    [Fact]
    public void Disabled_list_is_enforced_while_its_schedule_is_active()
    {
        var rules = ActiveRuleSetBuilder.Build(
            [List(1, false, (RuleType.Domain, "reddit.com"))], [MondayMorning(1)], [], MondayTen);

        Assert.Contains("reddit.com", rules.Domains);
    }

    [Fact]
    public void Schedule_outside_its_window_does_not_activate_list()
    {
        var rules = ActiveRuleSetBuilder.Build(
            [List(1, false, (RuleType.Domain, "reddit.com"))], [MondayMorning(1)], [], MondayTen.AddHours(3));

        Assert.Empty(rules.Domains);
    }

    [Fact]
    public void Disabled_schedule_does_not_activate_list()
    {
        var rules = ActiveRuleSetBuilder.Build(
            [List(1, false, (RuleType.Domain, "reddit.com"))], [MondayMorning(1, enabled: false)], [], MondayTen);

        Assert.Empty(rules.Domains);
    }

    [Fact]
    public void Enforcing_lock_on_list_activates_it_even_when_disabled()
    {
        var rules = ActiveRuleSetBuilder.Build(
            [List(2, false, (RuleType.Domain, "x.com"))], [], [Enforcing(LockType.Timer, 2)], MondayTen);

        Assert.Contains("x.com", rules.Domains);
    }

    [Fact]
    public void Global_lock_freezes_lists_but_does_not_activate_disabled_ones()
    {
        var rules = ActiveRuleSetBuilder.Build(
            [List(2, false, (RuleType.Domain, "x.com"))], [], [Enforcing(LockType.Timer, null)], MondayTen);

        Assert.Empty(rules.Domains);
    }

    [Fact]
    public void Non_enforcing_lock_is_ignored()
    {
        var notEnforcing = new LockEvaluation(new LockRecord { Type = LockType.Timer, BlockListId = 2 }, false, null);

        var rules = ActiveRuleSetBuilder.Build([List(2, false, (RuleType.Domain, "x.com"))], [], [notEnforcing], MondayTen);

        Assert.Empty(rules.Domains);
    }

    [Fact]
    public void Frozen_turkey_lock_sets_flag()
    {
        var rules = ActiveRuleSetBuilder.Build([], [], [Enforcing(LockType.FrozenTurkey, null)], MondayTen);

        Assert.True(rules.FrozenTurkeyActive);
    }

    [Fact]
    public void Rules_from_several_lists_are_merged_sorted_and_deduplicated()
    {
        var rules = ActiveRuleSetBuilder.Build(
        [
            List(1, true, (RuleType.Domain, "zz.com"), (RuleType.Domain, "aa.com")),
            List(2, true, (RuleType.Domain, "aa.com")),
        ], [], [], MondayTen);

        Assert.Equal(new[] { "aa.com", "zz.com" }, rules.Domains);
    }

    [Fact]
    public void Each_rule_type_goes_into_its_own_bucket()
    {
        var rules = ActiveRuleSetBuilder.Build([List(1, true,
            (RuleType.UrlPattern, "youtube.com/shorts/*"),
            (RuleType.UrlKeyword, "casino"),
            (RuleType.TitleKeyword, "breaking news"),
            (RuleType.ExecutablePath, @"c:\games\game.exe"))], [], [], MondayTen);

        Assert.Equal(new[] { "youtube.com/shorts/*" }, rules.UrlPatterns);
        Assert.Equal(new[] { "casino" }, rules.UrlKeywords);
        Assert.Equal(new[] { "breaking news" }, rules.TitleKeywords);
        Assert.Equal(new[] { @"c:\games\game.exe" }, rules.ExecutablePaths);
        Assert.Empty(rules.Domains);
        Assert.True(rules.WebBlockActive);
    }
}
