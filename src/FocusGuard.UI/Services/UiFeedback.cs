using System.Windows;
using FocusGuard.Core.Ipc;
using Wpf.Ui;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace FocusGuard.UI.Services;

/// <summary>Dialogs and snackbars, plus the one place that turns service errors into plain sentences.</summary>
public sealed class UiFeedback(IContentDialogService dialogs, ISnackbarService snackbar)
{
    private static readonly TimeSpan ToastTime = TimeSpan.FromSeconds(5);

    public IContentDialogService Dialogs { get; } = dialogs;

    public Window? Owner => Application.Current.MainWindow;

    public void Success(string title, string message = "") =>
        snackbar.Show(title, message, ControlAppearance.Secondary, new SymbolIcon(SymbolRegular.CheckmarkCircle24), ToastTime);

    public void Info(string title, string message = "") =>
        snackbar.Show(title, message, ControlAppearance.Secondary, new SymbolIcon(SymbolRegular.Info24), ToastTime);

    public void Problem(string title, string message) =>
        snackbar.Show(title, message, ControlAppearance.Caution, new SymbolIcon(SymbolRegular.Warning24), TimeSpan.FromSeconds(7));

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText = "Cancel")
    {
        var result = await Dialogs.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 },
            PrimaryButtonText = confirmText,
            CloseButtonText = cancelText,
        });
        return result == ContentDialogResult.Primary;
    }

    public async Task<string?> PromptAsync(string title, string label, string initial, string confirmText)
    {
        var box = new Wpf.Ui.Controls.TextBox { Text = initial, PlaceholderText = label, MinWidth = 360 };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = confirmText,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        var result = await Dialogs.ShowAsync(dialog, CancellationToken.None);
        var text = box.Text.Trim();
        return result == ContentDialogResult.Primary && text.Length > 0 ? text : null;
    }

    /// <summary>Runs a service call and reports failures; returns false if it failed.</summary>
    public async Task<bool> TryAsync(Func<Task> action, string? successTitle = null)
    {
        try
        {
            await action();
            if (successTitle is not null) Success(successTitle);
            return true;
        }
        catch (ServiceUnavailableException)
        {
            Problem("FocusGuard service isn't running", "Nothing was changed. Start the service, then try again.");
        }
        catch (ServiceRequestException ex) when (ex.IsLockRefusal)
        {
            Problem("Locked", ex.Message);
        }
        catch (ServiceRequestException ex) when (ex.Code == IpcErrorCodes.NotFound)
        {
            Problem("Already gone", ex.Message + " The list has been refreshed.");
        }
        catch (ServiceRequestException ex)
        {
            Problem("That didn't work", ex.Message);
        }
        return false;
    }
}
