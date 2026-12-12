using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Scheduling;

namespace FocusGuard.Core.Enforcement;

/// <summary>Everything that must be blocked right now, merged across active blocklists.</summary>
public sealed record ActiveRuleSet(
    IReadOnlyList<long> ActiveBlockListIds,
    IReadOnlyList<string> Domains,
    IReadOnlyList<string> UrlPatterns,
    IReadOnlyList<string> UrlKeywords,
    IReadOnlyList<string> TitleKeywords,
    IReadOnlyList<string> ExecutableNames,
    IReadOnlyList<string> ExecutablePaths,
    bool FrozenTurkeyActive)
{
    public static ActiveRuleSet Empty { get; } = new([], [], [], [], [], [], [], false);

    public bool WebBlockActive =>
        Domains.Count > 0 || UrlPatterns.Count > 0 || UrlKeywords.Count > 0 || TitleKeywords.Count > 0;

    public bool AppBlockActive => ExecutableNames.Count > 0 || ExecutablePaths.Count > 0;
}

public static class ActiveRuleSetBuilder
{
    /// <summary>
    /// A blocklist is active when it is switched on, when one of its enabled schedules is in a window,
    /// or when an enforcing lock targets it. Global locks (no blocklist) only freeze edits; they do not
    /// switch on lists that were off.
    /// </summary>
    public static ActiveRuleSet Build(IEnumerable<BlockList> lists, IEnumerable<Schedule> schedules,
        IEnumerable<LockEvaluation> locks, DateTime localNow)
    {
        var enforcing = locks.Where(l => l.IsEnforcing).ToList();
        var lockedListIds = enforcing.Where(l => l.Lock.BlockListId is not null)
                                     .Select(l => l.Lock.BlockListId!.Value)
                                     .ToHashSet();
        var scheduledListIds = schedules.Where(s => ScheduleEngine.IsScheduleActive(s, localNow))
                                        .Select(s => s.BlockListId)
                                        .ToHashSet();

        var active = lists.Where(l => l.Enabled || scheduledListIds.Contains(l.Id) || lockedListIds.Contains(l.Id))
                          .ToList();
        var rules = active.SelectMany(l => l.Rules).ToList();

        IReadOnlyList<string> Collect(RuleType type) =>
            rules.Where(r => r.Type == type).Select(r => r.Value)
                 .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        return new ActiveRuleSet(
            active.Select(l => l.Id).Order().ToList(),
            Collect(RuleType.Domain),
            Collect(RuleType.UrlPattern),
            Collect(RuleType.UrlKeyword),
            Collect(RuleType.TitleKeyword),
            Collect(RuleType.ExecutableName),
            Collect(RuleType.ExecutablePath),
            FrozenTurkeyActive: enforcing.Any(l => l.Lock.Type == LockType.FrozenTurkey));
    }
}
