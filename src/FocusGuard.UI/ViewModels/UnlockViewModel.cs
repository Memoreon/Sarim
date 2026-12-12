using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusGuard.UI.Services;

namespace FocusGuard.UI.ViewModels;

/// <summary>
/// Random-text unlock: the service issues a fresh code per attempt, the user types it by hand
/// (the input box blocks the clipboard), and a wrong submission burns the code.
/// </summary>
public sealed partial class UnlockViewModel(AppServices app, long lockId, string lockTitle) : ObservableObject
{
    public string LockTitle { get; } = lockTitle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(MatchedCount))]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    public partial string Challenge { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(MatchedCount), nameof(HasTypo))]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    public partial string Typed { get; set; } = "";

    [ObservableProperty] public partial string Error { get; private set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; private set; }

    /// <summary>Characters typed correctly from the start.</summary>
    public int MatchedCount
    {
        get
        {
            var n = 0;
            while (n < Typed.Length && n < Challenge.Length && Typed[n] == Challenge[n]) n++;
            return n;
        }
    }

    public bool HasTypo => MatchedCount < Typed.Length;

    public string ProgressText => Challenge.Length == 0
        ? ""
        : HasTypo
            ? $"Typo at character {MatchedCount + 1}. Fix it to continue."
            : $"{MatchedCount} of {Challenge.Length} characters";

    public event EventHandler? Completed;

    public async Task LoadChallengeAsync()
    {
        IsBusy = true;
        try
        {
            Challenge = (await app.Client.RequestUnlockChallengeAsync(lockId)).Text;
            Typed = "";
            Error = "";
        }
        catch (ServiceUnavailableException)
        {
            Error = "The FocusGuard service isn't reachable.";
        }
        catch (ServiceRequestException ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
            SubmitCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanSubmit() => !IsBusy && Challenge.Length > 0 && Typed.Length == Challenge.Length && !HasTypo;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        IsBusy = true;
        SubmitCommand.NotifyCanExecuteChanged();
        try
        {
            await app.Client.SubmitUnlockAsync(lockId, Typed);
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (ServiceUnavailableException)
        {
            Error = "The FocusGuard service isn't reachable. Nothing was unlocked.";
        }
        catch (ServiceRequestException ex)
        {
            var message = ex.Message;
            IsBusy = false;
            await LoadChallengeAsync();
            if (Error.Length == 0) Error = message + " Here's a new code.";
        }
        finally
        {
            IsBusy = false;
            SubmitCommand.NotifyCanExecuteChanged();
        }
    }
}
