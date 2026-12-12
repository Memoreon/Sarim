using System.Windows;
using FocusGuard.UI.ViewModels;
using Wpf.Ui.Controls;

namespace FocusGuard.UI.Views.Dialogs;

public partial class UnlockWindow : FluentWindow
{
    public UnlockWindow(UnlockViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        viewModel.Completed += (_, _) => DialogResult = true;
        Loaded += async (_, _) =>
        {
            await viewModel.LoadChallengeAsync();
            Entry.Focus();
        };
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
