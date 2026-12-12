using FocusGuard.Core.Data;
using FocusGuard.Core.Enforcement;
using FocusGuard.Core.Locking;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;

namespace FocusGuard.Service.Enforcement;

/// <summary>Immutable picture of what is enforced right now. Only locks still in Active status are included.</summary>
public sealed record EnforcementSnapshot(ActiveRuleSet Rules, IReadOnlyList<LockEvaluation> Locks, DateTimeOffset ComputedUtc)
{
    public static EnforcementSnapshot Empty { get; } = new(ActiveRuleSet.Empty, [], DateTimeOffset.MinValue);

    public bool AnyLockEnforcing => Locks.Any(l => l.IsEnforcing);

    public bool IsBlockListEditable(long blockListId) => LockEngine.IsBlockListEditable(blockListId, Locks);
}

public interface IEnforcementSnapshotProvider
{
    EnforcementSnapshot Current { get; }
}

/// <summary>
/// Re-evaluates locks and schedules against the database and publishes a new <see cref="EnforcementSnapshot"/>.
/// Lock timelines are re-derived from the stored checkpoint on every refresh (so skipped writes never
/// double-count time); progress is persisted every few seconds and status changes immediately.
/// </summary>
public sealed class EnforcementEngine(BlockListRepository blockLists, ScheduleRepository schedules, LockRepository locks,
    LogRepository logs, ISystemClock clock, TimeZoneInfo timeZone, ILogger<EnforcementEngine> logger) : IEnforcementSnapshotProvider
{
    private const long PersistIntervalMs = 5_000;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<long, long> _lastPersistUptime = [];
    private volatile EnforcementSnapshot _current = EnforcementSnapshot.Empty;

    public EnforcementSnapshot Current => _current;

    public async Task<EnforcementSnapshot> RefreshAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var activeLocks = await locks.GetActiveAsync(ct);
            var allSchedules = await schedules.GetAllAsync(ct);
            var allLists = await blockLists.GetAllAsync(ct);
            var schedulesById = allSchedules.ToDictionary(s => s.Id);

            var evaluations = new List<LockEvaluation>(activeLocks.Count);
            foreach (var stored in activeLocks)
            {
                var evaluation = LockEngine.Evaluate(stored, clock, id => schedulesById.GetValueOrDefault(id), timeZone);
                await PersistAsync(stored, evaluation.Lock, ct);

                if (evaluation.Lock.Status == LockStatus.Active)
                    evaluations.Add(evaluation);
            }

            var localNow = TimeZoneInfo.ConvertTime(clock.UtcNow, timeZone).DateTime;
            var rules = ActiveRuleSetBuilder.Build(allLists, allSchedules, evaluations, localNow);

            var snapshot = new EnforcementSnapshot(rules, evaluations, clock.UtcNow);
            _current = snapshot;
            return snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task PersistAsync(LockRecord stored, LockRecord updated, CancellationToken ct)
    {
        if (updated.Status != stored.Status)
        {
            await locks.UpdateAsync(updated, ct);
            _lastPersistUptime.Remove(updated.Id);
            var detail = $"Lock {updated.Id} ({updated.Type}) ended: {updated.Status}.";
            logger.LogInformation("{Detail}", detail);
            await logs.AddAsync(new LogEntry { Kind = LogKind.System, Category = "lock", Detail = detail, TimestampUtc = clock.UtcNow }, ct);
            return;
        }

        if (updated.Timeline is null || updated.Timeline == stored.Timeline)
            return;

        var due = !_lastPersistUptime.TryGetValue(updated.Id, out var last) || clock.UptimeMs - last >= PersistIntervalMs;
        if (!due)
            return;

        await locks.UpdateAsync(updated, ct);
        _lastPersistUptime[updated.Id] = clock.UptimeMs;
    }
}
