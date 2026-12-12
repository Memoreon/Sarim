using System.Windows.Controls;
using FocusGuard.UI.ViewModels;

namespace FocusGuard.UI.Views.Pages;

public partial class LocksPage : Page
{
    public LocksPage(LocksViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
    }
}
