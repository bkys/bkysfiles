using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using BkysFiles.Models;
using BkysFiles.Services;
using BkysFiles.ViewModels;

namespace BkysFiles.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        // 让窗口显式固定主题变体，弹出层（Flyout/菜单）才能跟随应用主题
        if (Application.Current is { } app)
        {
            RequestedThemeVariant = app.ActualThemeVariant;
            app.ActualThemeVariantChanged += (_, _) =>
            {
                if (Application.Current is { } current)
                {
                    RequestedThemeVariant = current.ActualThemeVariant;
                }
            };
        }

        DataContextChanged += (_, _) => AttachViewModel();
        KeyDown += OnWindowKeyDown;

        DragDrop.SetAllowDrop(FavoritesList, true);
        FavoritesList.AddHandler(DragDrop.DragOverEvent, OnFavoritesDragOver);
        FavoritesList.AddHandler(DragDrop.DropEvent, OnFavoritesDrop);
    }

    private PaneView ActivePaneView =>
        ReferenceEquals(_viewModel?.ActivePane, _viewModel?.RightPane) ? RightPaneView : LeftPaneView;

    public void FocusActivePane()
    {
        ActivePaneView.FocusList();
    }

    private void AttachViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as MainWindowViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;

            var settings = _viewModel.Settings;
            if (settings.WindowWidth >= MinWidth) Width = settings.WindowWidth;
            if (settings.WindowHeight >= MinHeight) Height = settings.WindowHeight;
            if (settings.WindowMaximized) WindowState = WindowState.Maximized;

            ApplyPaneLayout();
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        var settings = _viewModel?.Settings;
        if (settings?.WindowX is { } x && settings.WindowY is { } y && !settings.WindowMaximized)
        {
            try
            {
                var virtualBounds = Screens.All
                    .Select(screen => screen.Bounds)
                    .Aggregate((left, right) =>
                    {
                        var x1 = Math.Min(left.X, right.X);
                        var y1 = Math.Min(left.Y, right.Y);
                        var x2 = Math.Max(left.Right, right.Right);
                        var y2 = Math.Max(left.Bottom, right.Bottom);
                        return new PixelRect(x1, y1, x2 - x1, y2 - y1);
                    });

                var restored = new PixelRect(x, y, (int)Width, (int)Height);
                if (virtualBounds.Intersects(restored))
                {
                    Position = new PixelPoint(x, y);
                }
            }
            catch
            {
                // 屏幕信息不可用时保持居中
            }
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsDualPane))
        {
            ApplyPaneLayout();
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.IsSettingsOpen)
                 && _viewModel?.IsSettingsOpen == true)
        {
            EnsureSettingsPanel();
            ApplySettingsHeight();
        }
    }

    /// <summary>设置面板高度固定为桌面总高度的 2/3。</summary>
    private void ApplySettingsHeight()
    {
        try
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen is null) return;

            var height = screen.Bounds.Height / screen.Scaling * 2.0 / 3.0;
            if (height > 0) SettingsCard.Height = height;
        }
        catch
        {
            // 屏幕信息不可用时保持默认高度
        }
    }

    /// <summary>设置面板按需创建，避免启动阶段构建大量隐藏控件。</summary>
    private void EnsureSettingsPanel()
    {
        if (SettingsHost.Content is null)
        {
            SettingsHost.Content = new SettingsPanel();
        }
    }

    private void ApplyPaneLayout()
    {
        var dual = _viewModel?.IsDualPane ?? true;
        PaneColumns.ColumnDefinitions[1].Width = dual ? new GridLength(9) : new GridLength(0);
        PaneColumns.ColumnDefinitions[2].Width = dual
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(0);
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        _viewModel?.SaveState(this);
    }

    private void OnSidebarItemClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        if (sender is Button { DataContext: SidebarItem item })
        {
            _viewModel.NavigateActive(item.Path);
        }
    }

    private void OnFavoriteItemClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        if (sender is Button { DataContext: SidebarItem item })
        {
            _viewModel.OpenFavoriteInNewTab(item);
        }
    }

    private void OnRemoveFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;

        var item = (sender as Control)?.DataContext as SidebarItem;
        if (item is null)
        {
            var path = _viewModel.ActiveTab?.CurrentPath;
            item = _viewModel.Favorites.FirstOrDefault(
                favorite => string.Equals(favorite.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        if (item is not null) _viewModel.RemoveFavorite(item);
    }

    private void OnNetworkLocationClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        if (sender is Button { DataContext: SidebarItem item })
        {
            _viewModel.NavigateActive(item.Path);
        }
    }

    private void OnRemoveNetworkLocationClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;

        var item = (sender as Control)?.DataContext as SidebarItem;
        if (item is not null) _viewModel.RemoveNetworkLocation(item);
    }

    private void OnAddNetworkLocationMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null) _ = _viewModel.AddNetworkLocationAsync();
    }

    private void OnMapNetworkDriveMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null) _ = _viewModel.MapNetworkDriveAsync();
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        _viewModel?.OpenSettingsCommand.Execute(null);
    }

    private void OnSettingsBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        _viewModel?.CloseSettingsCommand.Execute(null);
    }

    private void OnSettingsCardPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnFavoritesDragOver(object? sender, DragEventArgs e)
    {
        var paths = FileDragDrop.GetPaths(e.Data);
        e.DragEffects = paths is not null && paths.Any(Directory.Exists)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnFavoritesDrop(object? sender, DragEventArgs e)
    {
        if (_viewModel is null) return;

        var paths = FileDragDrop.GetPaths(e.Data);
        if (paths is null) return;

        e.Handled = true;

        var added = 0;
        foreach (var path in paths.Where(Directory.Exists))
        {
            if (_viewModel.AddFavoritePath(path)) added++;
        }

        if (added == 0)
        {
            _viewModel.SetStatus("只能把文件夹拖入收藏夹");
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is null) return;

        if (_viewModel.IsSettingsOpen && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            _viewModel.CloseSettingsCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // 设置面板打开时，避免后台文件操作快捷键被触发
        if (_viewModel.IsSettingsOpen) return;

        var pane = _viewModel.ActivePane;
        var tab = pane?.ActiveTab;
        if (pane is null || tab is null) return;

        var settings = _viewModel.Settings;
        string? action = null;

        foreach (var definition in ShortcutService.Definitions)
        {
            if (ShortcutService.Matches(settings, definition.Id, e))
            {
                action = definition.Id;
                break;
            }
        }

        if (action is null) return;

        var isTextInput = FocusManager?.GetFocusedElement() is TextBox;
        if (isTextInput && IsTextEditingAction(action)) return;

        switch (action)
        {
            case ShortcutActions.NewTab:
                _ = pane.NewTabAsync();
                break;
            case ShortcutActions.CloseTab:
                pane.CloseTab(pane.ActiveTab);
                break;
            case ShortcutActions.NextTab:
                pane.NextTab();
                break;
            case ShortcutActions.PreviousTab:
                pane.PreviousTab();
                break;
            case ShortcutActions.EditPath:
                ActivePaneView.BeginEditPath();
                break;
            case ShortcutActions.Filter:
                ActivePaneView.FocusFilter();
                break;
            case ShortcutActions.Refresh:
                _ = tab.RefreshAsync();
                break;
            case ShortcutActions.Back:
                tab.BackCommand.Execute(null);
                break;
            case ShortcutActions.Forward:
                tab.ForwardCommand.Execute(null);
                break;
            case ShortcutActions.Up:
                tab.UpCommand.Execute(null);
                break;
            case ShortcutActions.Open:
                tab.Open(null);
                break;
            case ShortcutActions.Properties:
                tab.ShowProperties(null);
                break;
            case ShortcutActions.SelectAll:
                ActivePaneView.SelectAll();
                break;
            case ShortcutActions.Copy:
                tab.CopySelection();
                break;
            case ShortcutActions.Cut:
                tab.CutSelection();
                break;
            case ShortcutActions.Paste:
                _ = tab.PasteAsync();
                break;
            case ShortcutActions.CopyPath:
                _ = tab.CopyPathAsync();
                break;
            case ShortcutActions.Rename:
                _ = tab.RenameAsync();
                break;
            case ShortcutActions.NewFolder:
                _ = tab.NewFolderAsync();
                break;
            case ShortcutActions.Delete:
                _ = tab.DeleteAsync();
                break;
            case ShortcutActions.DeletePermanently:
                _ = tab.DeletePermanentlyAsync();
                break;
            case ShortcutActions.ToggleDualPane:
                _viewModel.ToggleDualPaneCommand.Execute(null);
                break;
            case ShortcutActions.TogglePreview:
                _viewModel.TogglePreviewCommand.Execute(null);
                break;
            case ShortcutActions.ActivateLeftPane:
                _viewModel.SetActivePane(_viewModel.LeftPane);
                break;
            case ShortcutActions.ActivateRightPane:
                _viewModel.SetActivePane(_viewModel.RightPane);
                break;
            case ShortcutActions.ToggleTheme:
                _viewModel.ToggleThemeCommand.Execute(null);
                break;
            case ShortcutActions.Settings:
                _viewModel.OpenSettingsCommand.Execute(null);
                break;
        }

        e.Handled = true;
    }

    private static bool IsTextEditingAction(string action) => action is
        ShortcutActions.Copy or
        ShortcutActions.Cut or
        ShortcutActions.Paste or
        ShortcutActions.SelectAll or
        ShortcutActions.Open or
        ShortcutActions.Rename or
        ShortcutActions.NewFolder or
        ShortcutActions.Delete or
        ShortcutActions.DeletePermanently or
        ShortcutActions.Up;
}
