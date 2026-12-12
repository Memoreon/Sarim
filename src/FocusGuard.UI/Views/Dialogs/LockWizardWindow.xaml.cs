using System.Windows;
using FocusGuard.UI.ViewModels;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.Views.Dialogs;

public partial class LockWizardWindow : FluentWindow
{
    public LockWizardWindow(LockWizardViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.Completed += (_, _) => DialogResult = true;
    }

    public LockWizardViewModel ViewModel { get; }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
