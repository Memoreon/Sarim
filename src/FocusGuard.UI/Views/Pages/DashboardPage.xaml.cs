using System.Windows.Controls;
using FocusGuard.UI.ViewModels;

namespace FocusGuard.UI.Views.Pages;

public partial class DashboardPage : Page
{
    public DashboardPage(DashboardViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
