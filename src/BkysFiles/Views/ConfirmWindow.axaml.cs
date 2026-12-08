using Avalonia.Controls;
using Avalonia.Interactivity;

namespace BkysFiles.Views;

public partial class ConfirmWindow : Window
{
    public ConfirmWindow()
    {
        InitializeComponent();
    }

    private ConfirmWindow(string title, string message, string confirmText, bool danger) : this()
    {
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;

        if (danger)
        {
            ConfirmButton.Classes.Remove("accent");
            ConfirmButton.Classes.Add("danger");
        }

        Opened += (_, _) => ConfirmButton.Focus();
    }

    public static async Task<bool> ShowAsync(
        Window owner, string title, string message, string confirmText, bool danger)
    {
        var window = new ConfirmWindow(title, message, confirmText, danger);
        return await window.ShowDialog<bool>(owner);
    }

    private void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
