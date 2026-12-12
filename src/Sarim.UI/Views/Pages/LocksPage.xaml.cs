using System.Windows.Controls;
using Sarim.UI.ViewModels;

namespace Sarim.UI.Views.Pages;

public partial class LocksPage : Page
{
    public LocksPage(LocksViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
