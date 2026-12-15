using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BkysFiles.Models;
using BkysFiles.Services;
using BkysFiles.ViewModels;

namespace BkysFiles.Views;

public partial class MainWindow : Window
{
    private static readonly string[] SidebarSectionKeys = { "QuickAccess", "Favorites", "Network", "Drives" };

    private MainWindowViewModel? _viewModel;

    // 侧边栏分区拖动排序状态
    private StackPanel? _sidebarDragSection;
    private Point _sidebarDragStart;
    private bool _sidebarDragging;
    private bool _sidebarReordering;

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
        // 在隧道阶段处理快捷键，避免 DataGrid/输入框先吞掉 Ctrl+C、Ctrl+V 等按键
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);

        DragDrop.SetAllowDrop(FavoritesList, true);
        DragDrop.SetAllowDrop(QuickAccessList, true);
        foreach (var list in new[] { FavoritesList, QuickAccessList })
        {
            list.AddHandler(DragDrop.DragOverEvent, OnSidebarListDragOver);
            list.AddHandler(DragDrop.DropEvent, OnSidebarListDrop);
        }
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

        ApplySidebarLayout();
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

    /// <summary>应用已保存的侧边栏分区顺序、显示与收起状态。</summary>
    private void ApplySidebarLayout()
    {
        if (_viewModel is null) return;

        var settings = _viewModel.Settings;
        var order = settings.SidebarSectionOrder
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(key => SidebarSectionKeys.Contains(key))
            .Distinct()
            .ToList();
        foreach (var key in SidebarSectionKeys)
        {
            if (!order.Contains(key)) order.Add(key);
        }

        foreach (var key in order)
        {
            if (GetSidebarSection(key) is not { } section) continue;

            SidebarSections.Children.Remove(section);
            SidebarSections.Children.Add(section);
        }

        var hidden = SplitSidebarKeys(settings.HiddenSidebarSections);
        var collapsed = SplitSidebarKeys(settings.CollapsedSidebarSections);

        foreach (var key in SidebarSectionKeys)
        {
            if (GetSidebarSection(key) is not { } section) continue;

            section.IsVisible = !hidden.Contains(key);
            SetSidebarCollapsed(key, collapsed.Contains(key));
        }

        SyncSidebarVisibilityMenu();
    }

    private void SetSidebarCollapsed(string key, bool collapsed)
    {
        if (GetSidebarBody(key) is { } body) body.IsVisible = !collapsed;

        var header = GetSidebarSection(key)?.Children.OfType<Border>().FirstOrDefault();
        if (header is null) return;

        foreach (var button in header.GetVisualDescendants().OfType<Button>())
        {
            if (!button.Classes.Contains("sectionChevron")) continue;

            if (button.Content is TextBlock glyph) glyph.Text = collapsed ? "\uE76C" : "\uE70D";
            break;
        }
    }

    private void SaveSidebarLayout()
    {
        if (_viewModel is null) return;

        var settings = _viewModel.Settings;
        var order = SidebarSections.Children.OfType<StackPanel>()
            .Select(panel => panel.Tag as string)
            .Where(key => !string.IsNullOrEmpty(key))
            .ToList();
        var hidden = SidebarSectionKeys
            .Where(key => GetSidebarSection(key)?.IsVisible == false)
            .ToList();
        var collapsed = SidebarSectionKeys
            .Where(key => GetSidebarBody(key)?.IsVisible == false)
            .ToList();

        settings.SidebarSectionOrder = string.Join(',', order);
        settings.HiddenSidebarSections = string.Join(',', hidden);
        settings.CollapsedSidebarSections = string.Join(',', collapsed);
        SettingsService.Save(settings);
    }

    private void SyncSidebarVisibilityMenu()
    {
        MenuQuickAccess.IsChecked = SectionQuickAccess.IsVisible;
        MenuFavorites.IsChecked = SectionFavorites.IsVisible;
        MenuNetwork.IsChecked = SectionNetwork.IsVisible;
        MenuDrives.IsChecked = SectionDrives.IsVisible;
    }

    private void OnSidebarHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (FindSectionHeader(e.Source) is not { } header) return;
        if (header.Parent is not StackPanel section) return;
        if (!e.GetCurrentPoint(SidebarSections).Properties.IsLeftButtonPressed) return;

        _sidebarDragSection = section;
        _sidebarDragStart = e.GetPosition(SidebarSections);
        _sidebarDragging = false;
        // 捕获在稳定的父容器上，避免分区重排导致捕获丢失
        e.Pointer.Capture(SidebarSections);
    }

    private static Border? FindSectionHeader(object? source)
    {
        var current = source as Control;
        while (current is not null)
        {
            if (current is Border border && border.Classes.Contains("sectionHeader")) return border;
            current = current.Parent as Control;
        }
        return null;
    }

    private void OnSidebarHeaderPointerMoved(object? sender, PointerEventArgs e)
    {
        var section = _sidebarDragSection;
        if (section is null) return;

        var position = e.GetPosition(SidebarSections);
        if (!_sidebarDragging)
        {
            // 超过阈值才视为拖动，避免影响点击
            if (Math.Abs(position.Y - _sidebarDragStart.Y) < 5) return;
            _sidebarDragging = true;
        }

        StackPanel? target = null;
        var targetTop = 0.0;
        var targetHeight = 0.0;

        foreach (var child in SidebarSections.Children.OfType<StackPanel>())
        {
            if (!child.IsVisible || ReferenceEquals(child, section)) continue;

            if (child.TranslatePoint(new Point(0, 0), SidebarSections) is not { } origin) continue;

            if (position.Y >= origin.Y && position.Y <= origin.Y + child.Bounds.Height)
            {
                target = child;
                targetTop = origin.Y;
                targetHeight = child.Bounds.Height;
                break;
            }
        }

        if (target is null) return;

        ReorderSidebarSection(section, position, target, targetTop, targetHeight);
    }

    private void ReorderSidebarSection(StackPanel section, Point position, StackPanel target, double targetTop, double targetHeight)
    {
        // 移动分区期间会触发 PointerCaptureLost，需要避免状态被提前清空
        _sidebarReordering = true;
        try
        {
            SidebarSections.Children.Remove(section);
            var index = SidebarSections.Children.IndexOf(target);
            if (index < 0) return;
            if (position.Y > targetTop + targetHeight / 2) index++;
            SidebarSections.Children.Insert(Math.Clamp(index, 0, SidebarSections.Children.Count), section);
        }
        finally
        {
            _sidebarReordering = false;
        }
    }

    private void OnSidebarHeaderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var section = _sidebarDragSection;
        if (section is null) return;

        var changed = _sidebarDragging;
        if (changed)
        {
            // 以松开鼠标时的位置为准，避免最后没有触发移动事件导致需要再点一下
            ApplySidebarDrop(section, e.GetPosition(SidebarSections));
        }

        _sidebarDragSection = null;
        _sidebarDragging = false;
        e.Pointer.Capture(null);

        if (changed) SaveSidebarLayout();
    }

    /// <summary>按松开位置把分区插入到目标分区的前或后。</summary>
    private void ApplySidebarDrop(StackPanel section, Point position)
    {
        foreach (var child in SidebarSections.Children.OfType<StackPanel>())
        {
            if (!child.IsVisible || ReferenceEquals(child, section)) continue;

            if (child.TranslatePoint(new Point(0, 0), SidebarSections) is not { } origin) continue;

            if (position.Y >= origin.Y && position.Y <= origin.Y + child.Bounds.Height)
            {
                ReorderSidebarSection(section, position, child, origin.Y, child.Bounds.Height);
                return;
            }
        }
    }

    private void OnSidebarHeaderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        // 重排导致的捕获丢失不结束拖动
        if (_sidebarReordering) return;
        if (_sidebarDragSection is null) return;

        var changed = _sidebarDragging;
        _sidebarDragSection = null;
        _sidebarDragging = false;

        if (changed) SaveSidebarLayout();
    }

    private void OnToggleSidebarSectionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control control) return;

        var section = FindSidebarSection(control);
        if (section?.Tag is not string key) return;

        var body = GetSidebarBody(key);
        if (body is null) return;

        SetSidebarCollapsed(key, body.IsVisible);
        SaveSidebarLayout();
        e.Handled = true;
    }

    private void OnToggleSidebarVisibilityClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string key }) return;
        if (GetSidebarSection(key) is not { } section) return;

        section.IsVisible = !section.IsVisible;
        SyncSidebarVisibilityMenu();
        SaveSidebarLayout();
    }

    private void OnResetSidebarLayoutClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;

        var settings = _viewModel.Settings;
        settings.SidebarSectionOrder = string.Empty;
        settings.HiddenSidebarSections = string.Empty;
        settings.CollapsedSidebarSections = string.Empty;
        SettingsService.Save(settings);
        ApplySidebarLayout();
    }

    /// <summary>拖到快速访问/收藏夹条目上时把文件复制到对应目录；拖到收藏夹空白处则添加收藏。</summary>
    private void OnSidebarListDragOver(object? sender, DragEventArgs e)
    {
        var paths = FileDragDrop.GetPaths(e.Data);
        if (paths is null)
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        if (FindSidebarButtonItem(e.Source) is not null)
        {
            e.DragEffects = DragDropEffects.Copy;
        }
        else
        {
            e.DragEffects = ReferenceEquals(sender, FavoritesList) && paths.Any(Directory.Exists)
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        }

        e.Handled = true;
    }

    private async void OnSidebarListDrop(object? sender, DragEventArgs e)
    {
        var paths = FileDragDrop.GetPaths(e.Data);
        if (paths is null || _viewModel is null) return;

        e.Handled = true;

        if (FindSidebarButtonItem(e.Source) is { } item)
        {
            if (_viewModel.ActiveTab is { } tab)
            {
                await tab.TransferAsync(paths, item.Path, copy: true);
            }
            return;
        }

        if (!ReferenceEquals(sender, FavoritesList)) return;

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

    private static SidebarItem? FindSidebarButtonItem(object? source)
    {
        var control = source as Control;
        var button = control as Button ?? control?.FindAncestorOfType<Button>();
        return button?.DataContext as SidebarItem;
    }

    private StackPanel? GetSidebarSection(string key) => key switch
    {
        "QuickAccess" => SectionQuickAccess,
        "Favorites" => SectionFavorites,
        "Network" => SectionNetwork,
        "Drives" => SectionDrives,
        _ => null
    };

    private StackPanel? GetSidebarBody(string key) => key switch
    {
        "QuickAccess" => BodyQuickAccess,
        "Favorites" => BodyFavorites,
        "Network" => BodyNetwork,
        "Drives" => BodyDrives,
        _ => null
    };

    private static StackPanel? FindSidebarSection(Control control)
    {
        Control? current = control;
        while (current is not null)
        {
            if (current is StackPanel { Tag: string tag } panel && SidebarSectionKeys.Contains(tag)) return panel;
            current = current.Parent as Control;
        }
        return null;
    }

    private static HashSet<string> SplitSidebarKeys(string value) => value
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToHashSet();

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
