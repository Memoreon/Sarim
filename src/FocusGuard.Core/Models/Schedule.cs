namespace FocusGuard.Core.Models;

/// <summary>
/// A recurring weekly time window in local time. When <see cref="End"/> is earlier than
/// <see cref="Start"/> the window wraps past midnight into the following day.
/// </summary>
public sealed record TimeWindow
{
    public TimeWindow(DayOfWeek day, TimeOnly start, TimeOnly end)
    {
        if (start == end)
            throw new ArgumentException("A time window must have a non-zero length.", nameof(end));

        Day = day;
        Start = start;
        End = end;
    }

    public DayOfWeek Day { get; }
    public TimeOnly Start { get; }
    public TimeOnly End { get; }

    public bool WrapsMidnight => End < Start;

    public TimeSpan Duration => WrapsMidnight
        ? TimeSpan.FromDays(1) - (Start.ToTimeSpan() - End.ToTimeSpan())
        : End.ToTimeSpan() - Start.ToTimeSpan();
}

public sealed record Schedule
{
    public long Id { get; init; }
    public required string Name { get; init; }
    public long BlockListId { get; init; }
    public bool Enabled { get; init; } = true;
    public IReadOnlyList<TimeWindow> Windows { get; init; } = [];
}
