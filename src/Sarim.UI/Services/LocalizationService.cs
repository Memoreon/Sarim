using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using CommunityToolkit.Mvvm.ComponentModel;
using Sarim.Core.Globalization;

namespace Sarim.UI.Services;

/// <summary>
/// Live UI language. Strings live in swappable ResourceDictionaries (Resources/Localization/Strings.*.xaml):
/// XAML reads them with <c>{DynamicResource Key}</c>, C# with <see cref="L"/>. Switching swaps the dictionary,
/// the thread cultures and <see cref="FlowDirection"/> without a restart; view models listen to
/// <see cref="LanguageChanged"/> to rebuild the text they compose.
/// The display culture is ar-SA with the Gregorian calendar and Western digits (see <see cref="DisplayCultures"/>);
/// IPC and storage never use it.
/// </summary>
public sealed partial class LocalizationService : ObservableObject
{
    private const string DictionaryFolder = "pack://application:,,,/Sarim.UI;component/Resources/Localization/";
    private ResourceDictionary? _strings;

    public static LocalizationService Instance { get; } = new();

    private LocalizationService() { }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArabic), nameof(IsEnglish), nameof(FlowDirection), nameof(IsRightToLeft), nameof(Culture), nameof(XmlLanguage))]
    public partial DisplayLanguage Language { get; private set; } = DisplayLanguage.Arabic;

    public bool IsArabic => Language == DisplayLanguage.Arabic;
    public bool IsEnglish => Language == DisplayLanguage.English;
    public bool IsRightToLeft => IsArabic;
    public FlowDirection FlowDirection => IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    public CultureInfo Culture => DisplayCultures.For(Language);
    public XmlLanguage XmlLanguage => XmlLanguage.GetLanguage(DisplayCultures.NameOf(Language));

    /// <summary>Raised on the UI thread after the strings, cultures and direction have switched.</summary>
    public event EventHandler? LanguageChanged;

    public string this[string key] => Lookup(key) ?? key;

    /// <summary>Loads a language's strings and makes it current. Call once before the first window is built.</summary>
    public void Apply(DisplayLanguage language)
    {
        var resources = Application.Current.Resources;
        var next = new ResourceDictionary { Source = new Uri($"{DictionaryFolder}Strings.{DisplayCultures.NameOf(language)}.xaml", UriKind.Absolute) };

        var index = _strings is null ? -1 : resources.MergedDictionaries.IndexOf(_strings);
        if (index >= 0) resources.MergedDictionaries[index] = next;
        else resources.MergedDictionaries.Add(next);
        _strings = next;

        var culture = DisplayCultures.For(language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        var changed = Language != language;
        Language = language;
        if (!changed) OnPropertyChanged(nameof(FlowDirection)); // first load: let bindings settle anyway

        foreach (Window window in Application.Current.Windows)
            window.Language = XmlLanguage;

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    internal string? Lookup(string key) => _strings?[key] as string ?? Application.Current?.TryFindResource(key) as string;
}

/// <summary>Short-hand for composing localized text in view models.</summary>
public static class L
{
    private static LocalizationService Loc => LocalizationService.Instance;

    public static bool IsArabic => Loc.IsArabic;

    /// <summary>The string for <paramref name="key"/> in the current language (the key itself if missing).</summary>
    public static string T(string key) => Loc[key];

    /// <summary>A composite format string from the dictionary, filled with the display culture.</summary>
    public static string F(string key, params object?[] args) => string.Format(Loc.Culture, Loc[key], args);

    /// <summary>
    /// Count-aware text. Looks up <c>key.0</c>, <c>key.1</c>, <c>key.2</c> for those exact counts, then Arabic's
    /// <c>key.Few</c> (3–10) / <c>key.Many</c> (11+), then <c>key.Other</c>. <c>{0}</c> is the count.
    /// </summary>
    public static string Plural(string key, long count, params object?[] extra)
    {
        string? Find(string suffix) => Loc.Lookup($"{key}.{suffix}");
        var category = count % 100 is >= 3 and <= 10 ? "Few" : count % 100 >= 11 ? "Many" : "Other";
        var format = (count is 0 or 1 or 2 ? Find(count.ToString(CultureInfo.InvariantCulture)) : null)
                     ?? Find(category) ?? Find("Other") ?? key;
        var args = new object?[extra.Length + 1];
        args[0] = count.ToString(CultureInfo.InvariantCulture);
        Array.Copy(extra, 0, args, 1, extra.Length);
        return string.Format(Loc.Culture, format, args);
    }

    /// <summary>A duration in words: "ساعة و30 دقيقة" / "1 hour 30 minutes".</summary>
    public static string Words(TimeSpan duration) => LocalizedDuration.Words(duration, Loc.Language);

    /// <summary>A countdown with Western digits.</summary>
    public static string Clock(TimeSpan duration) => LocalizedDuration.Clock(duration, Loc.Language);

    /// <summary>
    /// Keeps a technical token (domain, path, .exe, version) left-to-right inside an Arabic sentence
    /// (LRE … PDF embedding, which WPF's bidi engine honours). No-op in English.
    /// </summary>
    public static string Ltr(string token) => Loc.IsArabic ? "‪" + token + "‬" : token;

    /// <summary>
    /// A user-entered name (blocklist, schedule) inside a localized sentence: FSI … PDI plus a mark of the UI
    /// direction on each side (see <see cref="BidiText.Isolate"/>), so an Arabic name never reorders an English
    /// sentence's digits and punctuation, nor an English name an Arabic one.
    /// </summary>
    public static string Name(string? name) => BidiText.Isolate(name, Loc.IsRightToLeft);

    /// <summary>Western-digit integer.</summary>
    public static string N(long value) => value.ToString("N0", Loc.Culture);

    /// <summary>The brand in the current language: صَارِم / Sarim.</summary>
    public static string Brand => T("Brand.Name");
}
