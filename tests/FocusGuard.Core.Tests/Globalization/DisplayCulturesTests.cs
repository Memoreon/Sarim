using System.Globalization;
using System.Text.Json;
using FocusGuard.Core.Globalization;
using FocusGuard.Core.Ipc;
using FocusGuard.Core.Models;
using FocusGuard.Core.Time;

namespace FocusGuard.Core.Tests.Globalization;

/// <summary>
/// The Arabic UI must never leak the ar-SA defaults (Um Al-Qura calendar, Arabic separators) into
/// display dates, numbers or anything that is serialized.
/// </summary>
public class DisplayCulturesTests
{
    [Fact]
    public void Arabic_display_culture_uses_the_gregorian_calendar()
    {
        var culture = DisplayCultures.Arabic;

        Assert.Equal("ar-SA", culture.Name);
        Assert.IsType<GregorianCalendar>(culture.DateTimeFormat.Calendar);
        Assert.Contains("2026", new DateTime(2026, 12, 12, 9, 30, 0).ToString("d", culture));
        Assert.Equal("2026", new DateTime(2026, 12, 12).ToString("yyyy", culture));
    }

    [Fact]
    public void Arabic_display_culture_uses_western_digits_and_separators()
    {
        var culture = DisplayCultures.Arabic;

        Assert.Equal(DigitShapes.None, culture.NumberFormat.DigitSubstitution);
        Assert.Equal("1,440", 1440.ToString("N0", culture));
        Assert.Equal("-5", (-5).ToString(culture));
        Assert.Equal("2.5", 2.5.ToString(culture));
    }

    [Fact]
    public void Display_cultures_are_read_only() =>
        Assert.True(DisplayCultures.Arabic.IsReadOnly && DisplayCultures.English.IsReadOnly);

    [Theory]
    [InlineData(null, DisplayLanguage.Arabic)]
    [InlineData("", DisplayLanguage.Arabic)]
    [InlineData("fr-FR", DisplayLanguage.Arabic)]
    [InlineData("ar-SA", DisplayLanguage.Arabic)]
    [InlineData("ar", DisplayLanguage.Arabic)]
    [InlineData("en-US", DisplayLanguage.English)]
    [InlineData("EN", DisplayLanguage.English)]
    public void Arabic_is_the_default_language(string? name, DisplayLanguage expected) =>
        Assert.Equal(expected, DisplayCultures.Parse(name));

    [Fact]
    public void Language_names_round_trip()
    {
        Assert.Equal("ar-SA", DisplayCultures.NameOf(DisplayLanguage.Arabic));
        Assert.Equal("en-US", DisplayCultures.NameOf(DisplayLanguage.English));
        Assert.Same(DisplayCultures.English, DisplayCultures.For(DisplayLanguage.English));
    }

    [Fact]
    public void Ipc_json_round_trips_timestamps_under_a_raw_ar_SA_thread_culture()
    {
        var timestamp = new DateTimeOffset(2026, 12, 12, 18, 5, 9, TimeSpan.Zero);
        var original = new LogEntry { TimestampUtc = timestamp, Kind = LogKind.System, Category = "lock", Detail = "قفل" };

        string json;
        LogEntry? back;
        using (new ThreadCulture(new CultureInfo("ar-SA")))
        {
            json = JsonSerializer.Serialize(original, IpcJson.Options);
            back = JsonSerializer.Deserialize<LogEntry>(json, IpcJson.Options);
        }

        Assert.Contains("2026-12-12T18:05:09", json);
        Assert.Equal(timestamp, back!.TimestampUtc);
    }

    [Fact]
    public void Countdown_text_keeps_western_digits_under_a_raw_ar_SA_thread_culture()
    {
        using var _ = new ThreadCulture(new CultureInfo("ar-SA"));
        Assert.Equal("1:05:09", DurationText.Clock(TimeSpan.FromSeconds(3909)));
    }

    /// <summary>Temporarily swaps the thread's culture (both formatting and UI).</summary>
    private sealed class ThreadCulture : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

        public ThreadCulture(CultureInfo culture)
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
}
