using Avalonia.Controls;
using Avalonia.Interactivity;

namespace BkysFiles.Views;

public partial class UpdateWindow : Window
{
    public const string Install = "install";
    public const string Later = "later";
    public const string Skip = "skip";

    public UpdateWindow()
    {
        InitializeComponent();
    }

    private UpdateWindow(string currentVersion, string latestVersion, string notes) : this()
    {
        VersionText.Text = $"当前版本 {currentVersion} → 新版本 {latestVersion}";
        NotesText.Text = string.IsNullOrWhiteSpace(notes) ? "本次更新暂无详细说明。" : notes;
    }

    public static Task<string?> ShowAsync(
        Window owner, string currentVersion, string latestVersion, string notes)
    {
        var window = new UpdateWindow(currentVersion, latestVersion, notes);
        return window.ShowDialog<string?>(owner);
    }

    private void OnInstallClick(object? sender, RoutedEventArgs e) => Close(Install);

    private void OnLaterClick(object? sender, RoutedEventArgs e) => Close(Later);

    private void OnSkipClick(object? sender, RoutedEventArgs e) => Close(Skip);
}
