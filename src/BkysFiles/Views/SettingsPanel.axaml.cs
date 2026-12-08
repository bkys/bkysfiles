using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BkysFiles.Services;
using BkysFiles.ViewModels;

namespace BkysFiles.Views;

public partial class SettingsPanel : UserControl
{
    public SettingsPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.CloseSettingsCommand.Execute(null);
    }

    private void OnRecordClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel) return;
        if (sender is not Button { DataContext: ShortcutEntryViewModel entry }) return;

        foreach (var item in viewModel.ShortcutEntries)
        {
            item.IsRecording = ReferenceEquals(item, entry);
        }

        Focus();
        e.Handled = true;
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel) return;

        var entry = viewModel.ShortcutEntries.FirstOrDefault(item => item.IsRecording);
        if (entry is null) return;

        if (e.Key == Key.Escape)
        {
            entry.IsRecording = false;
            e.Handled = true;
            return;
        }

        var gesture = ShortcutService.Capture(e);
        if (gesture is null)
        {
            e.Handled = true;
            return;
        }

        entry.IsRecording = false;
        entry.Gesture = gesture;
        e.Handled = true;
    }
}
