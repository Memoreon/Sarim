using FocusGuard.Core.Globalization;

namespace FocusGuard.Core.Tests.Globalization;

public class LocalizedDurationTests
{
    [Theory]
    [InlineData(30, "30 ثانية")]
    [InlineData(1, "ثانية واحدة")]
    [InlineData(60, "دقيقة واحدة")]
    [InlineData(120, "دقيقتان")]
    [InlineData(5 * 60, "5 دقائق")]
    [InlineData(10 * 60, "10 دقائق")]
    [InlineData(11 * 60, "11 دقيقة")]
    [InlineData(25 * 60, "25 دقيقة")]
    [InlineData(3600, "ساعة واحدة")]
    [InlineData(2 * 3600, "ساعتان")]
    [InlineData(4 * 3600, "4 ساعات")]
    [InlineData(90 * 60, "ساعة و30 دقيقة")]
    [InlineData(2 * 3600 + 2 * 60, "ساعتان ودقيقتان")]
    [InlineData(86400, "يوم واحد")]
    [InlineData(2 * 86400, "يومان")]
    [InlineData(3 * 86400, "3 أيام")]
    [InlineData(7 * 86400, "7 أيام")]
    [InlineData(14 * 86400, "14 يومًا")]
    [InlineData(86400 + 7200, "يوم وساعتان")]
    [InlineData(86400 + 300, "يوم واحد")] // a gap in the units stops the phrase, as in English
    [InlineData(0, "0 ثانية")]
    public void Arabic_words_follow_arabic_number_agreement(double seconds, string expected) =>
        Assert.Equal(expected, LocalizedDuration.Words(TimeSpan.FromSeconds(seconds), DisplayLanguage.Arabic));

    [Fact]
    public void English_words_are_unchanged() =>
        Assert.Equal("1 hour 30 minutes", LocalizedDuration.Words(TimeSpan.FromMinutes(90), DisplayLanguage.English));

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59.4, "0:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(2 * 86400 + 5, "48:00:05")]
    [InlineData(-3, "0:00")]
    public void Arabic_clock_uses_total_hours_with_western_digits(double seconds, string expected) =>
        Assert.Equal(expected, LocalizedDuration.Clock(TimeSpan.FromSeconds(seconds), DisplayLanguage.Arabic));

    [Fact]
    public void English_clock_is_unchanged() =>
        Assert.Equal("2d 00:00:05", LocalizedDuration.Clock(TimeSpan.FromSeconds(2 * 86400 + 5), DisplayLanguage.English));
}
