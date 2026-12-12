using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.UI.Services;
using FocusGuard.UI.Views.Dialogs;

namespace FocusGuard.UI.ViewModels;

public sealed partial class LocksViewModel : ObservableObject
{
    private readonly AppServices _app;

    public LocksViewModel(AppServices app)
    {
        _app = app;
        _app.Monitor.Updated += (_, _) =>
        {
            IsConnected = _app.Monitor.IsConnected;
            OnPropertyChanged(nameof(HasLocks));
        };
    }

    public ObservableCollection<LockItemViewModel> Locks => _app.Locks.Items;
    public bool HasLocks => Locks.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewLockCommand), nameof(UnlockWithTextCommand), nameof(RemoveLockCommand))]
    public partial bool IsConnected { get; private set; }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task NewLockAsync()
    {
        var wizard = new LockWizardWindow(new LockWizardViewModel(_app)) { Owner = _app.Feedback.Owner };
        if (wizard.ShowDialog() == true)
        {
            await _app.RefreshAllAsync();
            _app.Feedback.Success(L.T("Locks.Started"), wizard.ViewModel.ResultSummary);
        }
    }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task UnlockWithTextAsync(LockItemViewModel? item)
    {
        if (item is null || !item.CanUnlockWithText) return;
        var window = new UnlockWindow(new UnlockViewModel(_app, item.Id, item.Title)) { Owner = _app.Feedback.Owner };
        if (window.ShowDialog() == true)
        {
            await _app.RefreshAllAsync();
            _app.Feedback.Success(L.T("Locks.Unlocked"), L.F("Locks.UnlockedBody", item.Title));
        }
    }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task RemoveLockAsync(LockItemViewModel? item)
    {
        if (item is null || !item.CanRemove) return;
        if (!await _app.Feedback.ConfirmAsync(L.T("Locks.RemoveTitle"), L.F("Locks.RemoveBody", item.Title), L.T("Locks.RemoveConfirm")))
            return;
        if (await _app.Feedback.TryAsync(() => _app.Client.RemoveLockAsync(item.Id), L.T("Locks.Removed")))
            await _app.RefreshAllAsync();
    }
}
