using Wpf.Ui.Abstractions;

namespace Sarim.UI.Services;

/// <summary>Hands NavigationView the page instances built by the composition root (pages are long-lived).</summary>
public sealed class PageProvider(IReadOnlyDictionary<Type, object> pages) : INavigationViewPageProvider
{
    public object? GetPage(Type pageType) => pages.GetValueOrDefault(pageType);

    /// <summary>Every cached page, shown or not (the shell re-asserts their direction on a language switch).</summary>
    public IEnumerable<object> Pages => pages.Values;
}
