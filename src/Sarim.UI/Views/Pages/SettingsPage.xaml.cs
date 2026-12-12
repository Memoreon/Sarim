using System.Windows.Controls;
using Sarim.UI.ViewModels;

namespace Sarim.UI.Views.Pages;

public partial class SettingsPage : Page
{
    public SettingsPage(SettingsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        Loaded += async (_, _) => await viewModel.LoadServiceSettingsAsync();
    }
}
