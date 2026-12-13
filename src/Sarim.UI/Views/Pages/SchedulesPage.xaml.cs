using System.Windows;
using System.Windows.Controls;
using Sarim.UI.ViewModels;

namespace Sarim.UI.Views.Pages;

public partial class SchedulesPage : Page
{
    private readonly SchedulesViewModel _viewModel;

    public SchedulesPage(SchedulesViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    private void OnSlotsChanged(object sender, RoutedEventArgs e) => _viewModel.GridEdited();

    /// <summary>A schedule needs a blocklist: the empty state's shortcut to the Blocklists page.</summary>
    private void OnGoToBlocklists(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this) as MainWindow)?.RootNavigation.Navigate(typeof(BlocklistsPage));
}
