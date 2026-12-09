using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BkysFiles.Models;
using BkysFiles.Services;
using BkysFiles.ViewModels;

namespace BkysFiles.Views;

public partial class PaneView : UserControl
{
    private Point _dragStart;
    private bool _dragArmed;
    private bool _dragInProgress;
    private bool _skipBubbleRestore;
    private bool _calculateAllOnClick;
    private DispatcherTimer? _searchTimer;
    private PaneViewModel? _renamePane;

    // 拖动框选状态
    private Point _marqueeStart;
    private bool _marqueePending;
    private bool _marqueeActive;
    private readonly List<FileItem> _marqueeBase = new();
    private List<FileItem> _marqueeLast = new();

    public PaneView()
    {
        InitializeComponent();

        DataContextChanged += OnPaneDataContextChanged;
        OnPaneDataContextChanged(null, EventArgs.Empty);

        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPointerPressedBubble, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnPointerWheelChanged, RoutingStrategies.Tunnel);
        TabList.AddHandler(PointerPressedEvent, OnTabListPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        SizeChanged += (_, _) => ApplyResponsiveLayout();
        PathScroll.LayoutUpdated += OnPathScrollLayoutUpdated;

        AttachDragSource(FileGrid);
        AttachDragSource(IconList);

        FileGrid.LoadingRow += OnGridLoadingRow;

        DragDrop.SetAllowDrop(BookmarkBar, true);
        BookmarkBar.AddHandler(DragDrop.DragOverEvent, OnBookmarkDragOver);
        BookmarkBar.AddHandler(DragDrop.DropEvent, OnBookmarkDrop);

        // 收藏栏横向滚动：滚轮左右滚动，箭头按钮代替滚动条
        BookmarkScroll.AddHandler(PointerWheelChangedEvent, OnBookmarkWheelChanged,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        BookmarkScroll.SizeChanged += (_, _) => UpdateBookmarkScrollButtons();
        BookmarkScroll.ScrollChanged += (_, _) => UpdateBookmarkScrollButtons();
        BookmarkScroll.LayoutUpdated += (_, _) => UpdateBookmarkScrollButtons();
    }

    private void OnBookmarkWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        var delta = Math.Abs(e.Delta.Y) > double.Epsilon ? e.Delta.Y : e.Delta.X;
        if (Math.Abs(delta) < double.Epsilon) return;

        ScrollBookmarks(-delta * 80);
        e.Handled = true;
    }

    private void OnBookmarkScrollLeft(object? sender, RoutedEventArgs e) => ScrollBookmarks(-160);

    private void OnBookmarkScrollRight(object? sender, RoutedEventArgs e) => ScrollBookmarks(160);

    private void ScrollBookmarks(double delta)
    {
        var max = Math.Max(0, BookmarkScroll.Extent.Width - BookmarkScroll.Viewport.Width);
        var offset = Math.Clamp(BookmarkScroll.Offset.X + delta, 0, max);
        BookmarkScroll.Offset = new Vector(offset, 0);
    }

    private void UpdateBookmarkScrollButtons()
    {
        var overflow = BookmarkScroll.Extent.Width > BookmarkScroll.Viewport.Width + 1;
        BookmarkScrollLeft.IsVisible = overflow;
        BookmarkScrollRight.IsVisible = overflow;
        if (!overflow) return;

        var max = Math.Max(0, BookmarkScroll.Extent.Width - BookmarkScroll.Viewport.Width);
        BookmarkScrollLeft.IsEnabled = BookmarkScroll.Offset.X > 0.5;
        BookmarkScrollRight.IsEnabled = BookmarkScroll.Offset.X < max - 0.5;
    }

    private void OnRemoveBookmarkClick(object? sender, RoutedEventArgs e)
    {
        if (MainViewModel is not { } viewModel) return;
        if (sender is not MenuItem { Tag: SidebarItem item }) return;

        viewModel.RemoveFavorite(item);
    }

    private void AttachDragSource(Control control)
    {
        control.AddHandler(PointerPressedEvent, OnFilesPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(PointerMovedEvent, OnFilesPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        control.AddHandler(PointerReleasedEvent, OnFilesPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);

        DragDrop.SetAllowDrop(control, true);
        control.AddHandler(DragDrop.DragOverEvent, OnFilesDragOver);
        control.AddHandler(DragDrop.DropEvent, OnFilesDrop);
    }

    private PaneViewModel? Pane => DataContext as PaneViewModel;

    private MainWindowViewModel? MainViewModel =>
        (TopLevel.GetTopLevel(this) as Window)?.DataContext as MainWindowViewModel;

    public void BeginEditPath()
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        tab.PathInput = tab.PathEditText;
        tab.IsEditingPath = true;

        _ = FocusPathBoxAsync(tab);
    }

    private void OnPathBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        var source = e.Source as Control;

        // 文字编辑状态：点击输入框以外区域恢复面包屑
        if (tab.IsEditingPath)
        {
            if (source?.FindAncestorOfType<TextBox>() is not null) return;

            tab.PathInput = tab.PathEditText;
            tab.IsEditingPath = false;
            e.Handled = true;
            return;
        }

        // 点击面包屑按钮时保持导航行为，点击空白处切换为文字路径
        if (source?.FindAncestorOfType<Button>() is not null) return;

        BeginEditPath();
        _skipBubbleRestore = true;
        e.Handled = true;
    }

    private void OnPointerPressedBubble(object? sender, PointerPressedEventArgs e)
    {
        // 刚由路径栏点击进入编辑态时，跳过本次按下事件的冒泡恢复
        if (_skipBubbleRestore)
        {
            _skipBubbleRestore = false;
            return;
        }

        if (Pane is not { ActiveTab: { IsEditingPath: true } tab }) return;
        if ((e.Source as Control)?.FindAncestorOfType<TextBox>() is not null) return;

        tab.PathInput = tab.PathEditText;
        tab.IsEditingPath = false;
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        if (Pane is not { ActiveTab: { } tab }) return;
        if (Math.Abs(e.Delta.Y) < 0.01) return;

        // 仅在文件列表区域内响应，避免影响标签栏与工具栏
        if (e.Source is not Control source) return;
        var inFileArea = source.FindAncestorOfType<DataGrid>() is not null
                         || ReferenceEquals(source, IconList)
                         || IconList.IsVisualAncestorOf(source);
        if (!inFileArea) return;

        tab.CycleViewMode(e.Delta.Y > 0 ? 1 : -1);
        e.Handled = true;
    }

    private async Task FocusPathBoxAsync(DirectoryViewModel tab)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            await Task.Delay(40);
            if (!tab.IsEditingPath) return;

            PathBox.Focus();
            PathBox.SelectAll();

            if (PathBox.IsFocused) return;
        }
    }

    public void FocusFilter()
    {
        OpenFilter();
    }

    private void OpenFilter()
    {
        FlyoutBase.ShowAttachedFlyout(SearchButton);
        _ = FocusFilterBoxAsync();
    }

    private async Task FocusFilterBoxAsync()
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            await Task.Delay(40);
            FilterBox.Focus();
            FilterBox.SelectAll();

            if (FilterBox.IsFocused) return;
        }
    }

    public void FocusList()
    {
        FileGrid.Focus();
    }

    private void OnSearchClick(object? sender, RoutedEventArgs e)
    {
        OpenFilter();
    }

    private void OnFilterFlyoutOpened(object? sender, EventArgs e)
    {
        _ = FocusFilterBoxAsync();
    }

    private void ApplyResponsiveLayout()
    {
        if (FileGrid.Columns.Count < 4) return;

        var width = Bounds.Width;
        if (width <= 0) return;

        FileGrid.Columns[2].IsVisible = width >= 620;
        FileGrid.Columns[3].IsVisible = width >= 500;
    }

    private void OnPathScrollLayoutUpdated(object? sender, EventArgs e)
    {
        var max = Math.Max(0, PathScroll.Extent.Width - PathScroll.Viewport.Width);
        if (Math.Abs(PathScroll.Offset.X - max) > 0.5)
        {
            PathScroll.Offset = new Vector(max, 0);
        }
    }

    public void SelectAll()
    {
        FileGrid.SelectAll();
        FileGrid.Focus();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ActivatePane();

        // 点击内联输入框以外的任意位置时，立即提交正在编辑的名称
        // 事件源可能是 TextBox 内部的 TextPresenter，因此需要向上查找 TextBox
        var sourceBox = e.Source as TextBox
                        ?? (e.Source as Control)?.FindAncestorOfType<TextBox>();
        if (sourceBox is not { DataContext: FileItem { IsRenaming: true } })
        {
            var renaming = Pane?.ActiveTab?.RenamingItem;
            if (renaming is not null) _ = Pane!.ActiveTab!.CommitInlineRenameAsync(renaming);
        }

        // 按钮会吞掉 PointerPressed，需在隧道阶段记录 Ctrl 状态
        var pressedButton = e.Source as Button
                            ?? (e.Source as Control)?.FindAncestorOfType<Button>();
        if (pressedButton is { DataContext: FileItem } && pressedButton.Classes.Contains("link"))
        {
            _calculateAllOnClick = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        }
    }

    private void ActivatePane()
    {
        if (Pane is { } pane)
        {
            MainViewModel?.SetActivePane(pane);
        }
    }

    private void OnGridGotFocus(object? sender, GotFocusEventArgs e)
    {
        ActivatePane();
    }

    private void OnGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        var items = FileGrid.SelectedItems.OfType<FileItem>().ToArray();
        tab.UpdateSelection(items);
    }

    private void OnGridDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        // 双击“计算大小”等单元格按钮时不触发打开
        if ((e.Source as Control)?.FindAncestorOfType<Button>() is not null) return;

        var row = (e.Source as Control)?.FindAncestorOfType<DataGridRow>();
        if (row?.DataContext is FileItem file)
        {
            tab.Open(file);
            e.Handled = true;
            return;
        }

        // 双击空白处返回上一级
        if (MainViewModel?.Settings.DoubleClickBlankUp == true)
        {
            tab.UpCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnGridLoadingRow(object? sender, DataGridRowEventArgs e)
    {
        ApplyRowHeight(e.Row);

        e.Row.DataContextChanged -= OnRowDataContextChanged;
        e.Row.DataContextChanged += OnRowDataContextChanged;
    }

    private void OnRowDataContextChanged(object? sender, EventArgs e)
    {
        if (sender is DataGridRow row)
        {
            ApplyRowHeight(row);
        }
    }

    /// <summary>磁盘行需要额外高度显示容量信息，普通行保持默认高度。</summary>
    private static void ApplyRowHeight(DataGridRow row)
    {
        row.Height = row.DataContext is FileItem { IsDrive: true } ? 48 : 30;
    }

    private void OnPaneDataContextChanged(object? sender, EventArgs e)
    {
        if (_renamePane is not null) _renamePane.RenameRequested -= OnRenameRequested;

        _renamePane = Pane;
        if (_renamePane is not null) _renamePane.RenameRequested += OnRenameRequested;
    }

    private void OnRenameRequested(FileItem item)
    {
        FileGrid.SelectedItem = item;
        FileGrid.ScrollIntoView(item, null);

        Dispatcher.UIThread.Post(FocusInlineRenameBox, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(FocusInlineRenameBox, DispatcherPriority.Background);
    }

    private void FocusInlineRenameBox()
    {
        foreach (var box in this.GetVisualDescendants().OfType<TextBox>())
        {
            if (box.Name != "InlineRenameBox" || !box.IsVisible) continue;

            box.Focus();

            // 与资源管理器一致：文件只选中主文件名，保留扩展名
            var name = box.Text ?? string.Empty;
            var extension = Path.GetExtension(name);
            box.SelectionStart = 0;
            box.SelectionEnd = string.IsNullOrEmpty(extension) ? name.Length : name.Length - extension.Length;
            return;
        }
    }

    private void OnInlineRenameAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox { DataContext: FileItem { IsRenaming: true } })
        {
            Dispatcher.UIThread.Post(FocusInlineRenameBox, DispatcherPriority.Background);
        }
    }

    private async void OnInlineRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: FileItem item }) return;

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await CommitInlineRenameAsync(item);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            item.IsRenaming = false;
        }
    }

    private async void OnInlineRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: FileItem item } && item.IsRenaming)
        {
            await CommitInlineRenameAsync(item);
        }
    }

    private async Task CommitInlineRenameAsync(FileItem item)
    {
        if (Pane?.ActiveTab is not { } tab) return;
        await tab.CommitInlineRenameAsync(item);
    }

    private void OnNewFolderMenuClick(object? sender, RoutedEventArgs e)
    {
        if (Pane?.ActiveTab is { } tab) _ = tab.NewFolderAsync();
    }

    private void OnNewShortcutMenuClick(object? sender, RoutedEventArgs e)
    {
        if (Pane?.ActiveTab is { } tab) _ = tab.NewShortcutAsync();
    }

    private void OnNewFileMenuClick(object? sender, RoutedEventArgs e)
    {
        if (Pane?.ActiveTab is not { } tab) return;
        if (sender is not MenuItem { Tag: string extension }) return;

        var defaultName = extension switch
        {
            ".txt" => "新建文本文档.txt",
            ".md" => "新建 Markdown 文档.md",
            ".bat" => "新建批处理文件.bat",
            ".zip" => "新建压缩文件.zip",
            _ => "新建文件" + extension
        };

        _ = tab.NewFileAsync(extension, defaultName);
    }

    private void OnAddNetworkLocationMenuClick(object? sender, RoutedEventArgs e)
    {
        if (MainViewModel is { } viewModel) _ = viewModel.AddNetworkLocationAsync();
    }

    private void OnMapNetworkDriveMenuClick(object? sender, RoutedEventArgs e)
    {
        if (MainViewModel is { } viewModel) _ = viewModel.MapNetworkDriveAsync();
    }

    private void OnCalculateSizeClick(object? sender, RoutedEventArgs e)
    {
        if (Pane?.ActiveTab is not { } tab) return;
        if (sender is not Control { DataContext: FileItem folder }) return;

        if (_calculateAllOnClick)
        {
            _calculateAllOnClick = false;
            _ = tab.CalculateAllFolderSizesAsync();
        }
        else
        {
            _ = tab.CalculateFolderSizeAsync(folder);
        }

        e.Handled = true;
    }

    private void OnGridSorting(object? sender, DataGridColumnEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;
        if (e.Column.Tag is not string tag || !Enum.TryParse<SortKey>(tag, out var key)) return;

        var descending = tab.SortKey == key && !tab.SortDescending;

        tab.SetSort(key, descending);

        Dispatcher.UIThread.Post(() => tab.SetSort(key, descending), DispatcherPriority.Background);
    }

    private void OnTabListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(TabList).Properties.IsMiddleButtonPressed) return;
        if (Pane is not { } pane) return;

        var item = (e.Source as Control)?.FindAncestorOfType<ListBoxItem>();
        if (item?.DataContext is DirectoryViewModel tab)
        {
            pane.CloseTab(tab);
            e.Handled = true;
        }
    }

    private void OnTabCloseClick(object? sender, RoutedEventArgs e)
    {
        if (Pane is not { } pane) return;

        if (sender is Button { DataContext: DirectoryViewModel tab })
        {
            pane.CloseTab(tab);
            e.Handled = true;
        }
    }

    private void OnNewTabClick(object? sender, RoutedEventArgs e)
    {
        if (Pane is { } pane)
        {
            _ = pane.NewTabAsync();
        }
    }

    private void OnTabListDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (Pane is not { } pane) return;

        var source = e.Source as Control;
        if (source?.FindAncestorOfType<Button>() is not null) return;

        if (source?.FindAncestorOfType<ListBoxItem>()?.DataContext is DirectoryViewModel tab)
        {
            pane.CloseTab(tab);
            e.Handled = true;
        }
    }

    private void OnBookmarkClick(object? sender, RoutedEventArgs e)
    {
        if (Pane is not { } pane) return;

        if (sender is Control { DataContext: SidebarItem item })
        {
            _ = pane.AddTabAsync(item.Path);
        }
    }

    private void OnBookmarkDragOver(object? sender, DragEventArgs e)
    {
        var paths = FileDragDrop.GetPaths(e.Data);
        if (paths is null)
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        // 拖到某个收藏项上时复制到该项目录；拖到空白处仍作为添加收藏
        e.DragEffects = FindBookmarkItem(e.Source) is not null || paths.Any(Directory.Exists)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnBookmarkDrop(object? sender, DragEventArgs e)
    {
        if (MainViewModel is not { } viewModel) return;

        var paths = FileDragDrop.GetPaths(e.Data);
        if (paths is null) return;

        e.Handled = true;

        if (FindBookmarkItem(e.Source) is { } item)
        {
            if (Pane?.ActiveTab is { } tab)
            {
                await tab.TransferAsync(paths, item.Path, copy: true);
            }
            return;
        }

        var added = 0;
        foreach (var path in paths.Where(Directory.Exists))
        {
            if (viewModel.AddFavoritePath(path)) added++;
        }

        if (added == 0)
        {
            viewModel.SetStatus("只能把文件夹拖入收藏栏");
        }
    }

    private static SidebarItem? FindBookmarkItem(object? source)
    {
        var control = source as Control;
        var button = control as Button ?? control?.FindAncestorOfType<Button>();
        return button?.DataContext as SidebarItem;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        var text = SearchBox.Text ?? string.Empty;
        if (text.Length == 0 && !tab.IsSearchActive) return;

        _searchTimer?.Stop();
        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer?.Stop();

            if (Pane?.ActiveTab is { } active)
            {
                _ = active.ApplySearchAsync(SearchBox.Text);
            }
        };
        _searchTimer.Start();
    }

    private void OnClearSearchClick(object? sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;

        if (Pane?.ActiveTab is { } tab)
        {
            _ = tab.ApplySearchAsync(string.Empty);
        }
    }

    private void OnBreadcrumbClick(object? sender, RoutedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;
        if (sender is Button { Tag: string path })
        {
            tab.IsEditingPath = false;
            _ = tab.NavigateAsync(path);
        }
    }

    private void OnEditPathClick(object? sender, RoutedEventArgs e)
    {
        BeginEditPath();
    }

    private void OnPathBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        if (e.Key == Key.Enter)
        {
            tab.IsEditingPath = false;
            _ = tab.NavigateAsync(PathBox.Text ?? string.Empty);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            tab.PathInput = tab.PathEditText;
            tab.IsEditingPath = false;
            e.Handled = true;
        }
    }

    private void OnPathBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (Pane is { ActiveTab: { } tab } && tab.IsEditingPath)
        {
            tab.PathInput = tab.PathEditText;
            tab.IsEditingPath = false;
        }
    }

    private void OnMoreClick(object? sender, RoutedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab } || MainViewModel is not { } viewModel) return;

        var flyout = new MenuFlyout();

        flyout.Items.Add(MakeItem("新建文件夹", () => _ = tab.NewFolderAsync(),
            new KeyGesture(Key.N, KeyModifiers.Control | KeyModifiers.Shift), "\uE8B7"));
        flyout.Items.Add(MakeItem("粘贴", () => _ = tab.PasteAsync(),
            new KeyGesture(Key.V, KeyModifiers.Control), "\uE77F"));
        flyout.Items.Add(MakeItem("刷新", () => _ = tab.RefreshAsync(),
            new KeyGesture(Key.F5), "\uE72C"));

        flyout.Items.Add(new Separator());

        flyout.Items.Add(MakeItem(
            viewModel.ShowHidden ? "隐藏隐藏文件" : "显示隐藏文件",
            () => viewModel.ToggleHiddenCommand.Execute(null), null, "\uE7B3"));
        flyout.Items.Add(MakeItem(
            viewModel.IsDualPane ? "切换为单栏" : "切换为双栏",
            () => viewModel.ToggleDualPaneCommand.Execute(null), null, "\uE8A9"));
        flyout.Items.Add(MakeItem(
            viewModel.IsPreviewVisible ? "隐藏预览面板" : "显示预览面板",
            () => viewModel.TogglePreviewCommand.Execute(null), null, "\uE8A1"));
        flyout.Items.Add(MakeItem("切换主题", () => viewModel.ToggleThemeCommand.Execute(null), null, "\uE706"));

        if (sender is Control control)
        {
            flyout.ShowAt(control);
        }
    }

    private void OnGridContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        ShowContextMenu(FileGrid, e);
    }

    private void OnIconListContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        ShowContextMenu(IconList, e);
    }

    private void ShowContextMenu(Control owner, ContextRequestedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab } pane) return;

        var file = FindFileItem(e.Source);

        if (file is not null)
        {
            if (owner is DataGrid grid)
            {
                if (!grid.SelectedItems.Contains(file))
                {
                    grid.SelectedItem = file;
                }
            }
            else if (owner is ListBox list && list.SelectedItems?.Contains(file) != true)
            {
                list.SelectedItem = file;
            }
        }
        else
        {
            ClearSelection(owner);
            tab.UpdateSelection(Array.Empty<FileItem>());
        }

        var flyout = new MenuFlyout();

        if (file is not null)
        {
            BuildFileMenu(flyout, pane, tab, file);
        }
        else
        {
            BuildBackgroundMenu(flyout, tab);
        }

        flyout.ShowAt(owner, true);
        e.Handled = true;
    }

    private void OnIconListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        var items = IconList.SelectedItems?.OfType<FileItem>().ToArray() ?? Array.Empty<FileItem>();
        tab.UpdateSelection(items);
    }

    private void OnIconListGotFocus(object? sender, GotFocusEventArgs e)
    {
        ActivatePane();
    }

    private void OnIconListDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab }) return;

        if ((e.Source as Control)?.FindAncestorOfType<ListBoxItem>()?.DataContext is FileItem file)
        {
            tab.Open(file);
            e.Handled = true;
            return;
        }

        // 双击空白处返回上一级
        if (MainViewModel?.Settings.DoubleClickBlankUp == true)
        {
            tab.UpCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static FileItem? FindFileItem(object? source)
    {
        if (source is not Control control) return null;

        var row = control.FindAncestorOfType<DataGridRow>();
        if (row?.DataContext is FileItem rowItem) return rowItem;

        var listItem = control.FindAncestorOfType<ListBoxItem>();
        return listItem?.DataContext as FileItem;
    }

    private static void ClearSelection(Control owner)
    {
        switch (owner)
        {
            case DataGrid grid:
                grid.SelectedItems.Clear();
                grid.SelectedItem = null;
                break;
            case ListBox list:
                list.SelectedItems?.Clear();
                list.SelectedItem = null;
                break;
        }
    }

    private void OnFilesPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control) return;
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;

        _dragStart = e.GetPosition(control);
        _dragArmed = true;

        var item = FindFileItem(e.Source);

        // 单击打开模式：按下即打开（保留 Ctrl/Shift 多选与拖拽）
        if (item is not null &&
            e.KeyModifiers == KeyModifiers.None &&
            MainViewModel?.Settings.OpenMode == "Single" &&
            Pane is { ActiveTab: { } activeTab })
        {
            activeTab.Open(item);
        }

        if (item is not null) return;

        var source = e.Source as Control;
        if (source?.FindAncestorOfType<DataGridColumnHeader>() is not null) return;
        if (source?.FindAncestorOfType<ScrollBar>() is not null) return;

        // 空白处按下：准备拖动框选；带 Ctrl/Shift 时保留原有选择
        _marqueeStart = e.GetPosition(control);
        _marqueePending = true;
        _marqueeActive = false;
        _marqueeBase.Clear();
        _marqueeLast.Clear();

        var additive = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0;
        if (additive)
        {
            if (Pane is { ActiveTab: { } keepTab }) _marqueeBase.AddRange(keepTab.SelectedItems);
        }
        else
        {
            ClearSelection(control);

            if (Pane is { ActiveTab: { } tab })
            {
                tab.UpdateSelection(Array.Empty<FileItem>());
            }
        }
    }

    private async void OnFilesPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control) return;

        if (_marqueePending || _marqueeActive)
        {
            UpdateMarquee(e, control);
            return;
        }

        if (!_dragArmed || _dragInProgress) return;

        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            _dragArmed = false;
            return;
        }

        var position = e.GetPosition(control);
        if (Math.Abs(position.X - _dragStart.X) < 6 && Math.Abs(position.Y - _dragStart.Y) < 6) return;

        var tab = Pane?.ActiveTab;
        _dragArmed = false;
        if (tab is null) return;

        var paths = tab.SelectedItems.Select(item => item.FullPath).ToList();
        if (paths.Count == 0) return;

        _dragInProgress = true;

        try
        {
            // 同时提供系统文件格式，支持拖到资源管理器、桌面、任务栏等位置
            var storageItems = await CreateStorageItemsAsync(paths);
            var data = FileDragDrop.Create(paths, storageItems);
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move | DragDropEffects.Copy);
        }
        catch
        {
            // 拖拽被取消时忽略
        }
        finally
        {
            _dragInProgress = false;
        }
    }

    private async Task<List<IStorageItem>> CreateStorageItemsAsync(IReadOnlyList<string> paths)
    {
        var items = new List<IStorageItem>();
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null) return items;

        foreach (var path in paths)
        {
            try
            {
                IStorageItem? item;
                if (Directory.Exists(path))
                {
                    item = await topLevel.StorageProvider.TryGetFolderFromPathAsync(path);
                }
                else
                {
                    item = await topLevel.StorageProvider.TryGetFileFromPathAsync(path);
                }

                if (item is not null) items.Add(item);
            }
            catch
            {
                // 跳过无法访问的路径
            }
        }

        return items;
    }

    private void OnFilesPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragArmed = false;

        if (_marqueeActive)
        {
            e.Pointer.Capture(null);
        }

        _marqueePending = false;
        _marqueeActive = false;
        _marqueeBase.Clear();
        _marqueeLast.Clear();
        MarqueeRect.IsVisible = false;
    }

    /// <summary>更新拖动框选矩形并按相交范围选择项目。</summary>
    private void UpdateMarquee(PointerEventArgs e, Control control)
    {
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var position = e.GetPosition(control);

        if (!_marqueeActive)
        {
            if (Math.Abs(position.X - _marqueeStart.X) < 4 && Math.Abs(position.Y - _marqueeStart.Y) < 4) return;

            _marqueeActive = true;
            _marqueePending = false;
            _dragArmed = false;
            e.Pointer.Capture(control);
            MarqueeRect.IsVisible = true;
        }

        var x = Math.Min(_marqueeStart.X, position.X);
        var y = Math.Min(_marqueeStart.Y, position.Y);
        var width = Math.Abs(position.X - _marqueeStart.X);
        var height = Math.Abs(position.Y - _marqueeStart.Y);

        Canvas.SetLeft(MarqueeRect, x);
        Canvas.SetTop(MarqueeRect, y);
        MarqueeRect.Width = width;
        MarqueeRect.Height = height;

        SelectItemsInRect(control, new Rect(x, y, width, height));
    }

    private void SelectItemsInRect(Control control, Rect rect)
    {
        var hits = new List<FileItem>();

        switch (control)
        {
            case DataGrid grid:
                foreach (var row in grid.GetVisualDescendants().OfType<DataGridRow>())
                {
                    if (row.DataContext is not FileItem file) continue;
                    if (row.TranslatePoint(new Point(0, 0), grid) is not { } origin) continue;
                    if (rect.Intersects(new Rect(origin, row.Bounds.Size))) hits.Add(file);
                }
                break;

            case ListBox list:
                foreach (var item in list.GetVisualDescendants().OfType<ListBoxItem>())
                {
                    if (item.DataContext is not FileItem file) continue;
                    if (item.TranslatePoint(new Point(0, 0), list) is not { } origin) continue;
                    if (rect.Intersects(new Rect(origin, item.Bounds.Size))) hits.Add(file);
                }
                break;

            default:
                return;
        }

        if (SameItems(hits, _marqueeLast)) return;
        _marqueeLast = hits;

        var selected = new HashSet<FileItem>(_marqueeBase);
        selected.UnionWith(hits);

        // 按列表当前顺序选择，保持与单击选择一致的顺序
        var itemsView = Pane?.ActiveTab?.ItemsView;
        var ordered = itemsView is null
            ? hits
            : itemsView.OfType<FileItem>().Where(selected.Contains).ToList();

        switch (control)
        {
            case DataGrid grid:
                grid.SelectedItems.Clear();
                foreach (var file in ordered) grid.SelectedItems.Add(file);
                break;

            case ListBox list:
                list.SelectedItems?.Clear();
                if (list.SelectedItems is null) break;
                foreach (var file in ordered) list.SelectedItems.Add(file);
                break;
        }
    }

    private static bool SameItems(List<FileItem> left, List<FileItem> right)
    {
        if (left.Count != right.Count) return false;
        for (var index = 0; index < left.Count; index++)
        {
            if (!ReferenceEquals(left[index], right[index])) return false;
        }
        return true;
    }

    private void OnFilesDragOver(object? sender, DragEventArgs e)
    {
        var paths = FileDragDrop.GetPaths(e.Data);
        e.DragEffects = paths is null
            ? DragDropEffects.None
            : e.KeyModifiers.HasFlag(KeyModifiers.Control)
                ? DragDropEffects.Copy
                : DragDropEffects.Move;
        e.Handled = true;
    }

    private async void OnFilesDrop(object? sender, DragEventArgs e)
    {
        var paths = FileDragDrop.GetPaths(e.Data);
        var tab = Pane?.ActiveTab;
        if (paths is null || tab is null) return;

        e.Handled = true;

        var target = tab.CurrentPath;
        if (FindFileItem(e.Source) is { IsDirectory: true } folder)
        {
            target = folder.FullPath;
        }

        var copy = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        await tab.TransferAsync(paths, target, copy);
    }

    private void OnViewClick(object? sender, RoutedEventArgs e)
    {
        if (Pane is not { ActiveTab: { } tab } || MainViewModel is not { } viewModel) return;

        var flyout = new MenuFlyout();

        flyout.Items.Add(MakeCheckItem("详细列表", tab.IsDetailsView,
            () => tab.ViewMode = FileViewMode.Details));
        flyout.Items.Add(MakeCheckItem("中等图标", tab.ViewMode == FileViewMode.Medium,
            () => tab.ViewMode = FileViewMode.Medium));
        flyout.Items.Add(MakeCheckItem("大图标", tab.ViewMode == FileViewMode.Large,
            () => tab.ViewMode = FileViewMode.Large));

        flyout.Items.Add(new Separator());

        flyout.Items.Add(MakeCheckItem("图标显示文件大小", viewModel.ShowIconSize,
            () => viewModel.ShowIconSize = !viewModel.ShowIconSize));
        flyout.Items.Add(MakeCheckItem("图标显示修改日期", viewModel.ShowIconDate,
            () => viewModel.ShowIconDate = !viewModel.ShowIconDate));

        if (sender is Control control)
        {
            flyout.ShowAt(control);
        }
    }

    private static MenuItem MakeCheckItem(string header, bool isChecked, Action action)
    {
        var item = new MenuItem { Header = (isChecked ? "✓ " : "   ") + header };
        item.Click += (_, _) => action();
        return item;
    }

    private void BuildFileMenu(MenuFlyout flyout, PaneViewModel pane, DirectoryViewModel tab, FileItem file)
    {
        flyout.Items.Add(MakeItem("打开", () => tab.Open(file),
            new KeyGesture(Key.Enter), "\uE8E5"));

        if (file.IsDirectory)
        {
            flyout.Items.Add(MakeItem("在新标签页中打开", () => _ = pane.AddTabAsync(file.FullPath),
                null, "\uE8A7"));
        }
        else
        {
            flyout.Items.Add(MakeItem("打开方式…", () => tab.OpenWith(file), null, "\uE7AC"));
        }

        flyout.Items.Add(new Separator());
        flyout.Items.Add(MakeItem("复制", tab.CopySelection,
            new KeyGesture(Key.C, KeyModifiers.Control), "\uE8C8"));
        flyout.Items.Add(MakeItem("剪切", tab.CutSelection,
            new KeyGesture(Key.X, KeyModifiers.Control), "\uE8C6"));
        flyout.Items.Add(MakeItem("粘贴", () => _ = tab.PasteAsync(),
            new KeyGesture(Key.V, KeyModifiers.Control), "\uE77F"));

        flyout.Items.Add(new Separator());
        flyout.Items.Add(MakeItem("重命名", () => _ = tab.RenameAsync(),
            new KeyGesture(Key.F2), "\uE8AC"));
        flyout.Items.Add(MakeItem("移到回收站", () => _ = tab.DeleteAsync(),
            new KeyGesture(Key.Delete), "\uE74D"));
        flyout.Items.Add(MakeItem("永久删除", () => _ = tab.DeletePermanentlyAsync(),
            new KeyGesture(Key.Delete, KeyModifiers.Shift), "\uE74D"));

        flyout.Items.Add(new Separator());
        flyout.Items.Add(MakeItem("复制路径", () => _ = tab.CopyPathAsync(),
            new KeyGesture(Key.C, KeyModifiers.Control | KeyModifiers.Shift), "\uE71B"));
        flyout.Items.Add(MakeItem("属性", () => tab.ShowProperties(file),
            new KeyGesture(Key.Enter, KeyModifiers.Alt), "\uE946"));
    }

    private void BuildBackgroundMenu(MenuFlyout flyout, DirectoryViewModel tab)
    {
        var viewModel = MainViewModel;

        flyout.Items.Add(MakeItem("新建文件夹", () => _ = tab.NewFolderAsync(),
            new KeyGesture(Key.N, KeyModifiers.Control | KeyModifiers.Shift), "\uE8B7"));
        flyout.Items.Add(MakeItem("粘贴", () => _ = tab.PasteAsync(),
            new KeyGesture(Key.V, KeyModifiers.Control), "\uE77F"));
        flyout.Items.Add(MakeItem("刷新", () => _ = tab.RefreshAsync(),
            new KeyGesture(Key.F5), "\uE72C"));

        if (viewModel is not null)
        {
            flyout.Items.Add(new Separator());
            flyout.Items.Add(MakeItem(
                viewModel.ShowHidden ? "隐藏隐藏文件" : "显示隐藏文件",
                () => viewModel.ToggleHiddenCommand.Execute(null), null, "\uE7B3"));
        }
    }

    private static MenuItem MakeItem(string header, Action action, KeyGesture? gesture = null, string? glyph = null)
    {
        var item = new MenuItem
        {
            Header = MakeMenuHeader(header, glyph)
        };
        AutomationProperties.SetName(item, header);

        if (gesture is not null) item.InputGesture = gesture;
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>菜单项标题：图标 + 文字；无图标时保留同宽空位，保证文字对齐。</summary>
    private static Control MakeMenuHeader(string text, string? glyph)
    {
        var panel = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };

        var icon = new TextBlock
        {
            Text = glyph ?? string.Empty,
            Width = 16,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        icon.Classes.Add("menuGlyph");
        panel.Children.Add(icon);

        panel.Children.Add(new TextBlock
        {
            Text = text,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        });

        return panel;
    }
}
