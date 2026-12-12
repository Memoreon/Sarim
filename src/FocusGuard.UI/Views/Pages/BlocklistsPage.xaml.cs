using System.Windows.Controls;
using FocusGuard.UI.ViewModels;

namespace FocusGuard.UI.Views.Pages;

public partial class BlocklistsPage : Page
{
    public BlocklistsPage(BlocklistsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
