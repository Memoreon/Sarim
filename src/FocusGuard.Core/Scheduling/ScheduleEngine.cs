using FocusGuard.Core.Models;

namespace FocusGuard.Core.Scheduling;

/// <summary>
/// Evaluates weekly schedules. Windows are mapped onto a single week timeline
/// (Sunday 00:00 = 0) as half-open ranges [start, end); windows that run past the
/// end of Saturday are split and wrapped to the start of the week.
/// </summary>
public static class ScheduleEngine
{
    private const long WeekTicks = TimeSpan.TicksPerDay * 7;

    public static bool IsActive(IEnumerable<TimeWindow> windows, DateTime localTime)
    {
        var t = TickOfWeek(localTime);
        return windows.SelectMany(Ranges).Any(r => r.Start <= t && t < r.End);
    }

    public static bool IsScheduleActive(Schedule schedule, DateTime localTime) =>
        schedule.Enabled && IsActive(schedule.Windows, localTime);

    public static bool Overlaps(TimeWindow a, TimeWindow b) =>
        Ranges(a).Any(ra => Ranges(b).Any(rb => ra.Start < rb.End && rb.Start < ra.End));

    public static bool HasOverlaps(IReadOnlyList<TimeWindow> windows)
    {
        for (var i = 0; i < windows.Count; i++)
            for (var j = i + 1; j < windows.Count; j++)
                if (Overlaps(windows[i], windows[j]))
                    return true;
        return false;
    }

    /// <summary>
    /// When the schedule is active at <paramref name="localTime"/>, returns the moment the
    /// continuous blocked period ends (adjacent/overlapping windows are merged).
    /// Returns <c>null</c> when not active and <see cref="DateTime.MaxValue"/> when the
    /// windows cover the entire week.
    /// </summary>
    public static DateTime? GetActiveBlockEnd(IEnumerable<TimeWindow> windows, DateTime localTime)
    {
        var baseRanges = windows.SelectMany(Ranges).ToList();
        // Duplicate one week ahead so we can walk forward linearly without wrap logic.
        var ranges = baseRanges.Concat(baseRanges.Select(r => (Start: r.Start + WeekTicks, End: r.End + WeekTicks))).ToList();

        var start = TickOfWeek(localTime);
        var cursor = start;
        var advanced = false;

        while (true)
        {
            var next = ranges.Where(r => r.Start <= cursor && cursor < r.End)
                             .Select(r => (long?)r.End)
                             .Max();
            if (next is null)
                break;

            advanced = true;
            cursor = next.Value;
            if (cursor - start >= WeekTicks)
                return DateTime.MaxValue;
        }

        return advanced ? localTime + TimeSpan.FromTicks(cursor - start) : null;
    }

    private static long TickOfWeek(DateTime t) =>
        (long)t.DayOfWeek * TimeSpan.TicksPerDay + t.TimeOfDay.Ticks;

    private static IEnumerable<(long Start, long End)> Ranges(TimeWindow w)
    {
        var start = (long)w.Day * TimeSpan.TicksPerDay + w.Start.Ticks;
        var end = start + w.Duration.Ticks;

        if (end <= WeekTicks)
        {
            yield return (start, end);
        }
        else
        {
            yield return (start, WeekTicks);
            yield return (0, end - WeekTicks);
        }
    }
}
