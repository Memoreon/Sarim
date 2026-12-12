using System.Globalization;

namespace FocusGuard.Core.Globalization;

/// <summary>The languages the desktop app and extension can show. Arabic is the default.</summary>
public enum DisplayLanguage
{
    Arabic,
    English,
}

/// <summary>
/// Display-only cultures. A plain <c>new CultureInfo("ar-SA")</c> defaults to the Um Al-Qura (Hijri) calendar
/// and Arabic separators, which would corrupt dates and break round-trips. The Arabic culture here keeps
/// Arabic names but uses the Gregorian calendar and invariant (Western) digits and separators.
/// Nothing that is stored or sent over IPC may use these: serialization stays invariant / ISO-8601.
/// </summary>
public static class DisplayCultures
{
    public const string ArabicName = "ar-SA";
    public const string EnglishName = "en-US";

    public static CultureInfo Arabic { get; } = CreateArabic();
    public static CultureInfo English { get; } = CultureInfo.ReadOnly(new CultureInfo(EnglishName, useUserOverride: false));

    public static CultureInfo For(DisplayLanguage language) => language == DisplayLanguage.English ? English : Arabic;

    public static string NameOf(DisplayLanguage language) => language == DisplayLanguage.English ? EnglishName : ArabicName;

    /// <summary>Anything that isn't English (including nothing saved yet) means Arabic.</summary>
    public static DisplayLanguage Parse(string? name) =>
        name is not null && name.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? DisplayLanguage.English : DisplayLanguage.Arabic;

    private static CultureInfo CreateArabic()
    {
        var culture = (CultureInfo)new CultureInfo(ArabicName, useUserOverride: false).Clone();

        // Prefer the Gregorian calendar with Arabic month names; any Gregorian variant beats Um Al-Qura.
        var gregorian = culture.OptionalCalendars.OfType<GregorianCalendar>()
            .OrderBy(c => c.CalendarType == GregorianCalendarTypes.Localized ? 0 : 1)
            .FirstOrDefault();
        culture.DateTimeFormat.Calendar = gregorian ?? throw new PlatformNotSupportedException("ar-SA has no Gregorian calendar.");

        var numbers = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        numbers.DigitSubstitution = DigitShapes.None;
        culture.NumberFormat = numbers;

        return CultureInfo.ReadOnly(culture);
    }
}
