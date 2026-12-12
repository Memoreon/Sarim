using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FocusGuard.UI.ViewModels;

namespace FocusGuard.UI.Views.Pages;

public partial class DashboardPage : Page
{
    public DashboardPage(DashboardViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();

        // Enter in the minutes box starts the session, like submitting a form. Listen to handled events too (the
        // number box consumes Enter to commit its text) and run after it, so the committed value is used.
        MinutesBox.AddHandler(KeyUpEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (viewModel.StartPomodoroCommand.CanExecute(null)) viewModel.StartPomodoroCommand.Execute(null);
            });
        }), handledEventsToo: true);
    }
}
