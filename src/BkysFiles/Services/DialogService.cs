using BkysFiles.Views;

namespace BkysFiles.Services;

public static class DialogService
{
    public static Task<string?> PromptAsync(string title, string message, string initialValue, bool allowPath = false)
    {
        var owner = AppServices.MainWindow;
        return owner is null
            ? Task.FromResult<string?>(null)
            : TextPromptWindow.ShowAsync(owner, title, message, initialValue, allowPath);
    }

    public static Task<bool> ConfirmAsync(string title, string message, string confirmText, bool danger = false)
    {
        var owner = AppServices.MainWindow;
        return owner is null
            ? Task.FromResult(false)
            : ConfirmWindow.ShowAsync(owner, title, message, confirmText, danger);
    }
}
