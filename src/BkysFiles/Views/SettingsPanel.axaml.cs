using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BkysFiles.Services;
using BkysFiles.ViewModels;

namespace BkysFiles.Views;

public partial class SettingsPanel : UserControl
{
    public SettingsPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        NavPanel.AddHandler(
            PointerWheelChangedEvent, OnNavPointerWheel, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private static readonly string[] Sections =
    {
        "Appearance", "Folder", "View", "Mouse", "System", "Shortcuts", "About"
    };

    private int _currentSection;

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        ViewModel?.CloseSettingsCommand.Execute(null);
    }

    /// <summary>设置左侧分类导航切换。</summary>
    private void OnSectionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key }) return;

        ShowSection(key);
        e.Handled = true;
    }

    private void ShowSection(string key)
    {
        var index = Array.IndexOf(Sections, key);
        if (index >= 0) _currentSection = index;

        SectionAppearance.IsVisible = key == "Appearance";
        SectionFolder.IsVisible = key == "Folder";
        SectionView.IsVisible = key == "View";
        SectionMouse.IsVisible = key == "Mouse";
        SectionSystem.IsVisible = key == "System";
        SectionShortcuts.IsVisible = key == "Shortcuts";
        SectionAbout.IsVisible = key == "About";

        foreach (var button in this.GetVisualDescendants().OfType<Button>())
        {
            if (!button.Classes.Contains("settingsNav")) continue;

            button.Classes.Set("active", string.Equals(button.Tag as string, key, StringComparison.Ordinal));
        }
    }

    /// <summary>在导航栏上滚动鼠标滚轮，切换上一个/下一个分类。</summary>
    private void OnNavPointerWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Math.Abs(e.Delta.Y) < 0.01) return;

        var step = e.Delta.Y > 0 ? -1 : 1;
        var index = Math.Clamp(_currentSection + step, 0, Sections.Length - 1);
        if (index != _currentSection)
        {
            ShowSection(Sections[index]);
        }

        e.Handled = true;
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
