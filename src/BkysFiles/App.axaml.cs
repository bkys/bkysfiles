using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BkysFiles.Services;
using BkysFiles.ViewModels;
using BkysFiles.Views;

namespace BkysFiles;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = SettingsService.Load();
            var arguments = desktop.Args ?? Array.Empty<string>();
            var background = arguments.Any(arg =>
                string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase));
            var startupPath = arguments
                .Where(arg => !arg.StartsWith("--", StringComparison.Ordinal))
                .FirstOrDefault(arg => Directory.Exists(arg) || File.Exists(arg));

            if (startupPath is not null && File.Exists(startupPath))
            {
                startupPath = Path.GetDirectoryName(startupPath);
            }

            var viewModel = new MainWindowViewModel(settings);
            var window = new MainWindow { DataContext = viewModel };

            AppServices.MainWindow = window;
            desktop.MainWindow = window;

            if (background)
            {
                window.ShowInTaskbar = false;
                window.WindowState = WindowState.Minimized;
            }

            window.Opened += async (_, _) =>
            {
                await viewModel.InitializeAsync(startupPath);
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    window.FocusActivePane,
                    Avalonia.Threading.DispatcherPriority.Background);

                if (!background)
                {
                    // 启动后自动检查 GitHub 发布页更新
                    _ = viewModel.CheckForUpdatesOnStartupAsync();
                }
            };

            if (ShellIntegrationService.IsWinEEnabled())
            {
                GlobalHotkeyService.Install(AppServices.ActivateMainWindow);
            }

            desktop.ShutdownRequested += (_, _) =>
            {
                GlobalHotkeyService.Uninstall();
                viewModel.SaveState(window);
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
