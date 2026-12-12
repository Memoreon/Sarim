using System.Globalization;
using FocusGuard.Core.Time;

namespace FocusGuard.Core.Globalization;

/// <summary>
/// Durations in the display language. English defers to <see cref="DurationText"/>; Arabic follows Arabic
/// number agreement (singular, dual, 3–10 plural, 11+ singular accusative) and always uses Western digits.
/// </summary>
public static class LocalizedDuration
{
    private sealed record Unit(string One, string Two, string Few, string Many);

    private static readonly Unit Day = new("يوم واحد", "يومان", "أيام", "يومًا");
    private static readonly Unit Hour = new("ساعة واحدة", "ساعتان", "ساعات", "ساعة");
    private static readonly Unit Minute = new("دقيقة واحدة", "دقيقتان", "دقائق", "دقيقة");
    private static readonly Unit Second = new("ثانية واحدة", "ثانيتان", "ثوانٍ", "ثانية");

    // After "و" a lone unit drops "واحد/واحدة": "ساعة و30 دقيقة", "يوم وساعتان".
    private static readonly Dictionary<Unit, string> Bare = new()
    {
        [Day] = "يوم", [Hour] = "ساعة", [Minute] = "دقيقة", [Second] = "ثانية",
    };

    /// <summary>The two largest non-zero units, e.g. "ساعة و30 دقيقة" / "1 hour 30 minutes".</summary>
    public static string Words(TimeSpan duration, DisplayLanguage language)
    {
        if (language == DisplayLanguage.English) return DurationText.Words(duration);

        var t = TimeSpan.FromSeconds(Math.Round(Math.Max(0, duration.TotalSeconds)));
        var parts = new List<(int Value, Unit Unit)>(2);
        var stopped = false;
        void Add(int value, Unit unit)
        {
            if (stopped || parts.Count == 2) return;
            if (value > 0) parts.Add((value, unit));
            else if (parts.Count == 1) stopped = true; // "1 day 0 hours 5 minutes" reads "1 day"
        }

        Add(t.Days, Day);
        Add(t.Hours, Hour);
        Add(t.Minutes, Minute);
        if (parts.Count == 0) Add(t.Seconds, Second);

        if (parts.Count == 0) return "0 " + Second.Many;
        if (parts.Count == 1) return Phrase(parts[0].Value, parts[0].Unit, standalone: true);
        return Phrase(parts[0].Value, parts[0].Unit, standalone: false) + " و" + Phrase(parts[1].Value, parts[1].Unit, standalone: false);
    }

    /// <summary>
    /// A countdown. Arabic uses total hours (<c>48:00:05</c>) so the figure stays purely numeric and reads the
    /// same in an LTR island; English keeps <see cref="DurationText.Clock"/> (<c>2d 00:00:05</c>).
    /// </summary>
    public static string Clock(TimeSpan duration, DisplayLanguage language)
    {
        if (language == DisplayLanguage.English) return DurationText.Clock(duration);

        var total = (long)Math.Round(Math.Max(0, duration.TotalSeconds), MidpointRounding.AwayFromZero);
        var hours = total / 3600;
        var minutes = total % 3600 / 60;
        var seconds = total % 60;
        var inv = CultureInfo.InvariantCulture;
        return hours > 0
            ? string.Create(inv, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(inv, $"{minutes}:{seconds:00}");
    }

    private static string Phrase(int value, Unit unit, bool standalone)
    {
        var n = value.ToString(CultureInfo.InvariantCulture);
        return value switch
        {
            1 => standalone ? unit.One : Bare[unit],
            2 => unit.Two,
            <= 10 => $"{n} {unit.Few}",
            _ => $"{n} {unit.Many}",
        };
    }
}
