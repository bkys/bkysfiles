using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace BkysFiles.Services;

public static class AppServices
{
    public static Window? MainWindow { get; set; }

    public static IClipboard? Clipboard => MainWindow?.Clipboard;

    /// <summary>从后台或最小化状态唤起主窗口。</summary>
    public static void ActivateMainWindow()
    {
        var window = MainWindow;
        if (window is null) return;

        if (!window.IsVisible)
        {
            window.Show();
        }

        window.ShowInTaskbar = true;
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }
}
