using System.Windows;
using Sarim.Core.Ipc;
using Wpf.Ui;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace Sarim.UI.Services;

/// <summary>Dialogs and snackbars, plus the one place that turns service errors into plain sentences.</summary>
public sealed class UiFeedback(IContentDialogService dialogs, ISnackbarService snackbar)
{
    private static readonly TimeSpan ToastTime = TimeSpan.FromSeconds(5);

    public IContentDialogService Dialogs { get; } = dialogs;

    public Window? Owner => Application.Current.MainWindow;

    public void Success(string title, string message = "")
    {
        snackbar.Show(title, message, ControlAppearance.Secondary, new SymbolIcon(SymbolRegular.CheckmarkCircle24), ToastTime);
        PaintToast();
    }

    public void Info(string title, string message = "")
    {
        snackbar.Show(title, message, ControlAppearance.Secondary, new SymbolIcon(SymbolRegular.Info24), ToastTime);
        PaintToast();
    }

    /// <summary>Neutral toasts use Sarim's flyout surface (deep navy in dark mode) instead of Wpf.Ui's charcoal.</summary>
    private void PaintToast() => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (snackbar.GetSnackbarPresenter()?.Content is not Snackbar toast || toast.Appearance != ControlAppearance.Secondary) return;
        toast.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
        toast.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "SarimCardBorderBrush");
    }, System.Windows.Threading.DispatcherPriority.Loaded);

    public void Problem(string title, string message) =>
        snackbar.Show(title, message, ControlAppearance.Caution, new SymbolIcon(SymbolRegular.Warning24), TimeSpan.FromSeconds(7));

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, string? cancelText = null)
    {
        var result = await Dialogs.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 460, LineHeight = 25 },
            PrimaryButtonText = confirmText,
            CloseButtonText = cancelText ?? L.T("Common.Cancel"),
        });
        return result == ContentDialogResult.Primary;
    }

    /// <summary>
    /// Confirmation for an action that can't be undone (deleting a blocklist or schedule). The confirm button is
    /// Sarim crimson (Danger), and Cancel is both the default and the focused button, so Enter never deletes.
    /// </summary>
    public async Task<bool> ConfirmDestructiveAsync(string title, string message, string confirmText, string? cancelText = null)
    {
        var closeText = cancelText ?? L.T("Common.Cancel");
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 460, LineHeight = 25 },
            PrimaryButtonText = confirmText,
            PrimaryButtonAppearance = ControlAppearance.Danger,
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
            FlowDirection = LocalizationService.Instance.FlowDirection,
        };
        dialog.Loaded += (_, _) => dialog.Dispatcher.BeginInvoke(() =>
        {
            foreach (var button in Descendants<Wpf.Ui.Controls.Button>(dialog))
            {
                if (Equals(button.Content, confirmText))
                {
                    // Wpf.Ui's Danger red is replaced by the brand crimson (#D92D20, hover #B42318, white text).
                    button.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "StrictLockCtaFillBrush");
                    button.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "StrictLockCtaFillBrush");
                    button.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "OnStrictLockCtaBrush");
                    button.SetResourceReference(Wpf.Ui.Controls.Button.MouseOverBackgroundProperty, "StrictLockCtaHoverBrush");
                    button.SetResourceReference(Wpf.Ui.Controls.Button.PressedBackgroundProperty, "StrictLockCtaHoverBrush");
                }
                else if (Equals(button.Content, closeText))
                {
                    button.Focus();
                }
            }
        }, System.Windows.Threading.DispatcherPriority.Input);
        var result = await Dialogs.ShowAsync(dialog, CancellationToken.None);
        return result == ContentDialogResult.Primary;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    public async Task<string?> PromptAsync(string title, string label, string initial, string confirmText)
    {
        var box = new Wpf.Ui.Controls.TextBox { Text = initial, PlaceholderText = label, MinWidth = 360 };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = confirmText,
            CloseButtonText = L.T("Common.Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            FlowDirection = LocalizationService.Instance.FlowDirection,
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
            Problem(L.T("Err.ServiceDownTitle"), L.T("Err.ServiceDownBody"));
        }
        catch (ServiceRequestException ex) when (ex.IsLockRefusal)
        {
            Problem(L.T("Err.LockedTitle"), ServiceErrors.Describe(ex));
        }
        catch (ServiceRequestException ex) when (ex.Code == IpcErrorCodes.NotFound)
        {
            Problem(L.T("Err.GoneTitle"), L.IsArabic ? L.T("Err.GoneBody") : ex.Message + " The list has been refreshed.");
        }
        catch (ServiceRequestException ex)
        {
            Problem(L.T("Err.FailedTitle"), ServiceErrors.Describe(ex));
        }
        return false;
    }
}

/// <summary>
/// Service refusals arrive as English sentences with an error code. English shows them as sent (unchanged
/// behaviour); Arabic maps the known ones to dictionary text and falls back to a plain message by code.
/// </summary>
public static class ServiceErrors
{
    private static readonly Dictionary<string, string> KnownMessages = new(StringComparer.Ordinal)
    {
        ["An item with that name already exists."] = "Err.Duplicate",
        ["The text did not match. Request a new challenge and try again."] = "Err.CodeMismatch",
        ["No valid challenge. Request a new unlock challenge."] = "Err.NoChallenge",
        ["Only random-text locks can be unlocked early."] = "Err.RandomOnly",
        ["This lock is currently enforcing and cannot be removed."] = "Err.LockEnforcing",
        ["DNS-over-HTTPS enforcement can't be turned off while a lock is active."] = "Err.DohLocked",
        ["Task Manager lockdown can't be turned off while a lock is active."] = "Err.TaskMgrLocked",
        ["This blocklist is protected by an active lock."] = "Err.LockedBody",
    };

    public static string Describe(ServiceRequestException ex)
    {
        if (!L.IsArabic) return ex.Message;
        if (KnownMessages.TryGetValue(ex.Message, out var key)) return L.T(key);
        return ex.Code switch
        {
            IpcErrorCodes.LockActive => L.T("Err.LockedBody"),
            IpcErrorCodes.NotFound => L.T("Err.GoneBody"),
            IpcErrorCodes.InvalidRequest => L.T("Err.Invalid"),
            _ => L.T("Err.Internal"),
        };
    }
}
