using System.Windows.Controls;
using Sarim.UI.ViewModels;

namespace Sarim.UI.Views.Pages;

public partial class BlocklistsPage : Page
{
    public BlocklistsPage(BlocklistsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
