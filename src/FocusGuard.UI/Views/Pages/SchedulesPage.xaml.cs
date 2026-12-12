using System.Windows;
using System.Windows.Controls;
using FocusGuard.UI.ViewModels;

namespace FocusGuard.UI.Views.Pages;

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
}
