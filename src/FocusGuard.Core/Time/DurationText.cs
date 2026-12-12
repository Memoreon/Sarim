namespace FocusGuard.Core.Time;

/// <summary>Human-readable durations for countdowns and confirmations.</summary>
public static class DurationText
{
    /// <summary><c>m:ss</c>, <c>h:mm:ss</c> or <c>Nd hh:mm:ss</c>, rounded to the nearest second.</summary>
    public static string Clock(TimeSpan duration)
    {
        var total = (long)Math.Round(Math.Max(0, duration.TotalSeconds), MidpointRounding.AwayFromZero);
        var t = TimeSpan.FromSeconds(total);

        if (t.Days > 0) return $"{t.Days}d {t.Hours:00}:{t.Minutes:00}:{t.Seconds:00}";
        if (t.Hours > 0) return $"{t.Hours}:{t.Minutes:00}:{t.Seconds:00}";
        return $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>The two largest non-zero units, e.g. "1 hour 30 minutes".</summary>
    public static string Words(TimeSpan duration)
    {
        var t = TimeSpan.FromSeconds(Math.Round(Math.Max(0, duration.TotalSeconds)));
        var parts = new List<string>(2);
        void Add(int value, string unit)
        {
            if (value > 0 && parts.Count < 2) parts.Add($"{value} {unit}{(value == 1 ? "" : "s")}");
            else if (parts.Count == 1) parts.Add(""); // stop after a gap so "1 day 0 hours 5 minutes" reads "1 day"
        }

        Add(t.Days, "day");
        Add(t.Hours, "hour");
        Add(t.Minutes, "minute");
        if (parts.Count == 0) Add(t.Seconds, "second");

        var text = string.Join(' ', parts.Where(p => p.Length > 0));
        return text.Length == 0 ? "0 seconds" : text;
    }
}
