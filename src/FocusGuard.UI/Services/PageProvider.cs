using Wpf.Ui.Abstractions;

namespace FocusGuard.UI.Services;

/// <summary>Hands NavigationView the page instances built by the composition root (pages are long-lived).</summary>
public sealed class PageProvider(IReadOnlyDictionary<Type, object> pages) : INavigationViewPageProvider
{
    public object? GetPage(Type pageType) => pages.GetValueOrDefault(pageType);
}
