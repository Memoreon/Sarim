using System.Windows;
using Sarim.UI.ViewModels;
using Wpf.Ui.Controls;

namespace Sarim.UI.Views.Dialogs;

public partial class LockWizardWindow : FluentWindow
{
    public LockWizardWindow(LockWizardViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.Completed += (_, _) => DialogResult = true;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LockWizardViewModel.Step)) FitToStep();
        };
    }

    /// <summary>
    /// Steps differ in height. WPF drops SizeToContent to Manual once the window is sized by hand, by DPI, or by the
    /// chrome, after which a shorter step leaves a void under the footer. Clear any fixed height and fit again.
    /// </summary>
    private void FitToStep()
    {
        if (SizeToContent == SizeToContent.Height) return;
        ClearValue(HeightProperty);
        SizeToContent = SizeToContent.Height;
    }

    public LockWizardViewModel ViewModel { get; }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
