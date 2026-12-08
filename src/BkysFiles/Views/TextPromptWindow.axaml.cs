using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace BkysFiles.Views;

public partial class TextPromptWindow : Window
{
    public TextPromptWindow()
    {
        InitializeComponent();
    }

    private readonly bool _allowPath;

    private TextPromptWindow(string title, string message, string initialValue, bool allowPath) : this()
    {
        _allowPath = allowPath;
        Title = title;
        MessageText.Text = message;
        ValueBox.Text = initialValue;

        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        });

        KeyDown += OnWindowKeyDown;
    }

    public static async Task<string?> ShowAsync(
        Window owner, string title, string message, string initialValue, bool allowPath = false)
    {
        var window = new TextPromptWindow(title, message, initialValue, allowPath);
        return await window.ShowDialog<string?>(owner);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            Commit();
            e.Handled = true;
        }
    }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        Commit();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    private void Commit()
    {
        var value = ValueBox.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            ShowError("名称不能为空");
            return;
        }

        if (!_allowPath && value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            ShowError("名称包含非法字符");
            return;
        }

        Close(value);
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
