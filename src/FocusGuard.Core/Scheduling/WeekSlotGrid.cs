using FocusGuard.Core.Models;

namespace FocusGuard.Core.Scheduling;

/// <summary>
/// A week of half-hour slots, the editing model behind the desktop app's schedule painter.
/// Converts to and from <see cref="TimeWindow"/>s: windows that don't sit on half-hour marks
/// round outward, and windows that wrap past midnight continue on the next day (Saturday wraps to Sunday).
/// </summary>
public sealed class WeekSlotGrid : IEquatable<WeekSlotGrid>
{
    public const int SlotMinutes = 30;
    public const int SlotsPerDay = 24 * 60 / SlotMinutes;

    private readonly bool[] _slots = new bool[7 * SlotsPerDay];

    public bool this[DayOfWeek day, int slot]
    {
        get => _slots[Index(day, slot)];
        set => _slots[Index(day, slot)] = value;
    }

    public bool IsEmpty => !_slots.Any(s => s);

    public static WeekSlotGrid FromWindows(IEnumerable<TimeWindow> windows)
    {
        var grid = new WeekSlotGrid();
        foreach (var w in windows)
        {
            var startMinute = (int)w.Start.ToTimeSpan().TotalMinutes;
            var first = startMinute / SlotMinutes;
            var endMinute = startMinute + (int)Math.Ceiling(w.Duration.TotalMinutes);
            var last = (endMinute + SlotMinutes - 1) / SlotMinutes; // exclusive, may run into the next day

            for (var s = first; s < last; s++)
            {
                var day = (DayOfWeek)(((int)w.Day + s / SlotsPerDay) % 7);
                grid[day, s % SlotsPerDay] = true;
            }
        }
        return grid;
    }

    /// <summary>One window per contiguous run of slots within a day. A full day becomes two windows.</summary>
    public IReadOnlyList<TimeWindow> ToWindows()
    {
        var result = new List<TimeWindow>();
        for (var d = 0; d < 7; d++)
        {
            var day = (DayOfWeek)d;
            var s = 0;
            while (s < SlotsPerDay)
            {
                if (!this[day, s]) { s++; continue; }

                var start = s;
                while (s < SlotsPerDay && this[day, s]) s++;

                if (start == 0 && s == SlotsPerDay)
                {
                    result.Add(new TimeWindow(day, SlotTime(0), SlotTime(SlotsPerDay / 2)));
                    result.Add(new TimeWindow(day, SlotTime(SlotsPerDay / 2), SlotTime(0)));
                }
                else
                {
                    result.Add(new TimeWindow(day, SlotTime(start), SlotTime(s % SlotsPerDay)));
                }
            }
        }
        return result;
    }

    /// <summary>Sets every slot in the inclusive rectangle (days compared by their <see cref="DayOfWeek"/> number).</summary>
    public void Fill(DayOfWeek fromDay, DayOfWeek toDay, int fromSlot, int toSlot, bool value)
    {
        var (d0, d1) = ((int)fromDay, (int)toDay);
        if (d0 > d1) (d0, d1) = (d1, d0);
        if (fromSlot > toSlot) (fromSlot, toSlot) = (toSlot, fromSlot);

        for (var d = d0; d <= d1; d++)
            for (var s = fromSlot; s <= toSlot; s++)
                this[(DayOfWeek)d, s] = value;
    }

    public void Clear() => Array.Clear(_slots);

    public WeekSlotGrid Clone()
    {
        var copy = new WeekSlotGrid();
        _slots.CopyTo(copy._slots, 0);
        return copy;
    }

    public static TimeOnly SlotTime(int slot) => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(slot * SlotMinutes));

    public bool Equals(WeekSlotGrid? other) => other is not null && _slots.AsSpan().SequenceEqual(other._slots);

    public override bool Equals(object? obj) => Equals(obj as WeekSlotGrid);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var s in _slots) hash.Add(s);
        return hash.ToHashCode();
    }

    private static int Index(DayOfWeek day, int slot)
    {
        if ((uint)day > 6) throw new ArgumentOutOfRangeException(nameof(day));
        if ((uint)slot >= SlotsPerDay) throw new ArgumentOutOfRangeException(nameof(slot));
        return (int)day * SlotsPerDay + slot;
    }
}
