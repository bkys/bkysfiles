using Avalonia.Controls;
using Avalonia.Interactivity;
using BkysFiles.Services;

namespace BkysFiles.Views;

public partial class ConflictWindow : Window
{
    public ConflictWindow()
    {
        InitializeComponent();
    }

    private ConflictWindow(string message) : this()
    {
        MessageText.Text = message;
        Opened += (_, _) => OverwriteButton.Focus();
    }

    public static Task<PasteConflictResolution> ShowAsync(Window owner, string message)
    {
        var window = new ConflictWindow(message);
        return window.ShowDialog<PasteConflictResolution>(owner);
    }

    private void OnOverwriteClick(object? sender, RoutedEventArgs e) => Close(PasteConflictResolution.Overwrite);

    private void OnKeepBothClick(object? sender, RoutedEventArgs e) => Close(PasteConflictResolution.Rename);

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(PasteConflictResolution.Cancel);
}
