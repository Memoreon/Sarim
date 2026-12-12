using FocusGuard.Core.Data;
using FocusGuard.Core.Models;

namespace FocusGuard.Core.Tests.Data;

public class LogRepositoryTests : DatabaseTestBase
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
    private LogRepository Repo => new(Db);

    private static LogEntry Entry(LogKind kind, DateTimeOffset at, string detail = "x") =>
        new() { Kind = kind, TimestampUtc = at, Category = "web", Detail = detail };

    [Fact]
    public async Task Recent_returns_newest_first_up_to_limit()
    {
        await Repo.AddAsync(Entry(LogKind.Block, T0, "first"));
        await Repo.AddAsync(Entry(LogKind.Block, T0.AddMinutes(2), "third"));
        await Repo.AddAsync(Entry(LogKind.Tamper, T0.AddMinutes(1), "second"));

        var recent = await Repo.GetRecentAsync(2);

        Assert.Equal(new[] { "third", "second" },recent.Select(e => e.Detail));
        Assert.Equal(LogKind.Tamper, recent[1].Kind);
        Assert.Equal(T0.AddMinutes(1), recent[1].TimestampUtc);
    }

    [Fact]
    public async Task CountSince_counts_only_matching_kind_after_cutoff()
    {
        await Repo.AddAsync(Entry(LogKind.Block, T0.AddDays(-1)));
        await Repo.AddAsync(Entry(LogKind.Block, T0));
        await Repo.AddAsync(Entry(LogKind.Block, T0.AddHours(3)));
        await Repo.AddAsync(Entry(LogKind.Tamper, T0.AddHours(1)));

        Assert.Equal(2, await Repo.CountSinceAsync(LogKind.Block, T0));
    }

    [Fact]
    public async Task Prune_deletes_entries_older_than_cutoff()
    {
        await Repo.AddAsync(Entry(LogKind.Block, T0.AddDays(-40)));
        await Repo.AddAsync(Entry(LogKind.Block, T0));

        Assert.Equal(1, await Repo.PruneOlderThanAsync(T0.AddDays(-30)));
        Assert.Single(await Repo.GetRecentAsync(10));
    }
}
