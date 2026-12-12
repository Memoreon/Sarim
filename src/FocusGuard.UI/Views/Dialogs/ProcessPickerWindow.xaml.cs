using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FocusGuard.Core.Models;
using FocusGuard.UI.Services;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.Views.Dialogs;

public sealed record PickedApp(RuleType Type, string Value);

public partial class ProcessPickerWindow : FluentWindow
{
    private IReadOnlyList<RunningApp> _all = [];

    public ProcessPickerWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    public PickedApp? Result { get; private set; }

    private async Task LoadAsync()
    {
        EmptyText.Text = "Looking for running apps…";
        EmptyText.Visibility = Visibility.Visible;
        _all = await Task.Run(RunningApps.Snapshot);
        ApplyFilter();
        Search.Focus();
    }

    private void ApplyFilter()
    {
        var query = Search.Text.Trim();
        var showBackground = ShowBackground.IsChecked == true;
        var items = _all
            .Where(a => showBackground || a.HasWindow)
            .Where(a => query.Length == 0
                        || a.ExecutableName.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || a.Path.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || a.WindowTitle.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        ProcessList.ItemsSource = items;
        EmptyText.Text = _all.Count == 0 ? "No apps found." : "Nothing matches. Try including background apps.";
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private void OnFilterChanged(object sender, RoutedEventArgs e) => ApplyFilter();
    private async void OnRefresh(object sender, RoutedEventArgs e) => await LoadAsync();

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        AddButton.IsEnabled = ProcessList.SelectedItem is RunningApp;

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) => OnAdd(sender, e);

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (ProcessList.SelectedItem is not RunningApp app) return;
        Result = ByPath.IsChecked == true
            ? new PickedApp(RuleType.ExecutablePath, app.Path)
            : new PickedApp(RuleType.ExecutableName, app.ExecutableName);
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
