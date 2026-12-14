using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Collections;
using BkysFiles.Models;
using BkysFiles.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BkysFiles.ViewModels;

public sealed partial class DirectoryViewModel : ObservableObject, IDisposable
{
    private readonly AppSettings _settings;
    private readonly Action<string> _reportStatus;
    private readonly List<string> _history = new();

    private int _historyIndex = -1;
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _iconCts;
    private CancellationTokenSource? _searchCts;
    private DateTime _directoryStamp;
    private bool _applyingViewMode;
    private bool _hasLoaded;
    private Task? _loadTask;

    public DirectoryViewModel(string path, AppSettings settings, Action<string> reportStatus)
    {
        _settings = settings;
        _reportStatus = reportStatus;

        var isMyComputer = FileSystemService.IsMyComputerPath(path);
        CurrentPath = isMyComputer ? FileSystemService.MyComputerPath : path;
        PathInput = isMyComputer ? "我的电脑" : path;
        Title = FileSystemService.GetDisplayName(CurrentPath);
        DriveInfoText = FileSystemService.GetDriveInfoText(CurrentPath);

        _history.Add(CurrentPath);
        _historyIndex = 0;

        ItemsView = CreateView(Array.Empty<FileItem>());
        UpdateBreadcrumbs();
        ApplyViewSettings();
    }

    public ObservableCollection<BreadcrumbItem> Breadcrumbs { get; } = new();

    public IReadOnlyList<FileItem> SelectedItems { get; private set; } = Array.Empty<FileItem>();

    [ObservableProperty]
    private string _currentPath;

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _pathInput;

    [ObservableProperty]
    private bool _isEditingPath;

    [ObservableProperty]
    private DataGridCollectionView _itemsView = null!;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private string _driveInfoText;

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private int _selectedCount;

    /// <summary>当前是否选中文件或文件夹。</summary>
    public bool HasSelection => SelectedCount > 0;

    /// <summary>请求在文件列表中开始内联重命名（由视图负责选中并滚动）。</summary>
    public event Action<FileItem>? RenameRequested;

    [ObservableProperty]
    private string _selectionSummary = string.Empty;

    [ObservableProperty]
    private FileItem? _selectedItem;

    [ObservableProperty]
    private SortKey _sortKey = SortKey.Name;

    [ObservableProperty]
    private bool _sortDescending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailsView))]
    [NotifyPropertyChangedFor(nameof(IsIconsView))]
    [NotifyPropertyChangedFor(nameof(IsLargeIcons))]
    [NotifyPropertyChangedFor(nameof(IconPixelSize))]
    private FileViewMode _viewMode;

    [ObservableProperty]
    private bool _showIconSize;

    [ObservableProperty]
    private bool _showIconDate;

    [ObservableProperty]
    private string _searchInput = string.Empty;

    [ObservableProperty]
    private bool _isSearchActive;

    [ObservableProperty]
    private string _searchSummary = string.Empty;

    public bool IsDetailsView => ViewMode == FileViewMode.Details;

    public bool IsIconsView => ViewMode != FileViewMode.Details;

    public bool IsLargeIcons => ViewMode == FileViewMode.Large;

    public int IconPixelSize => ViewMode switch
    {
        FileViewMode.Large => 256,
        FileViewMode.Medium => 64,
        _ => 16
    };

    partial void OnViewModeChanged(FileViewMode value)
    {
        ReloadIcons();

        if (_applyingViewMode) return;
        SaveViewModeForCurrentPath(value);
    }

    /// <summary>Ctrl+滚轮循环切换视图模式：向上更大图标，向下更小。</summary>
    public void CycleViewMode(int direction)
    {
        var index = ViewMode switch
        {
            FileViewMode.Medium => 1,
            FileViewMode.Large => 2,
            _ => 0
        };

        var next = (index + direction + 3) % 3;
        ViewMode = next switch
        {
            1 => FileViewMode.Medium,
            2 => FileViewMode.Large,
            _ => FileViewMode.Details
        };

        _reportStatus(ViewMode switch
        {
            FileViewMode.Large => "视图：大图标",
            FileViewMode.Medium => "视图：中等图标",
            _ => "视图：详细列表"
        });
    }

    public void ApplyViewSettings()
    {
        ShowIconSize = _settings.ShowIconSize;
        ShowIconDate = _settings.ShowIconDate;
        ApplySavedViewMode();
    }

    /// <summary>按当前文件夹记忆的模式切换视图；未记忆时使用默认视图。</summary>
    private void ApplySavedViewMode()
    {
        _applyingViewMode = true;
        try
        {
            ViewMode = ResolveViewMode(CurrentPath);
        }
        finally
        {
            _applyingViewMode = false;
        }
    }

    private FileViewMode ResolveViewMode(string path)
    {
        if (_settings.FolderViewModes.TryGetValue(NormalizeViewKey(path), out var saved))
        {
            return saved switch
            {
                "Large" => FileViewMode.Large,
                "Medium" => FileViewMode.Medium,
                _ => FileViewMode.Details
            };
        }

        return _settings.ViewMode switch
        {
            "Large" => FileViewMode.Large,
            "Medium" => FileViewMode.Medium,
            _ => FileViewMode.Details
        };
    }

    private void SaveViewModeForCurrentPath(FileViewMode mode)
    {
        var key = NormalizeViewKey(CurrentPath);
        var text = mode switch
        {
            FileViewMode.Large => "Large",
            FileViewMode.Medium => "Medium",
            _ => "Details"
        };

        if (_settings.FolderViewModes.TryGetValue(key, out var existing) && existing == text) return;

        _settings.FolderViewModes[key] = text;
        SettingsService.Save(_settings);
    }

    private static string NormalizeViewKey(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.ToLowerInvariant();
    }

    public bool CanGoBack => _historyIndex > 0;

    public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

    /// <summary>是否处于“我的电脑”虚拟目录。</summary>
    public bool IsMyComputer => FileSystemService.IsMyComputerPath(CurrentPath);

    /// <summary>地址栏编辑时展示的文本路径。</summary>
    public string PathEditText => IsMyComputer ? "我的电脑" : CurrentPath;

    public bool CanGoUp => !IsMyComputer;

    public bool IsEmpty => ItemCount == 0 && !IsLoading;

    partial void OnItemCountChanged(int value)
    {
        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>计算指定文件夹内所有文件的总大小并显示在大小列。</summary>
    public async Task CalculateFolderSizeAsync(FileItem folder)
    {
        if (!folder.IsDirectory || folder.IsCalculatingSize || folder.HasComputedSize) return;

        folder.IsCalculatingSize = true;

        try
        {
            var size = await Task.Run(() => FileSystemService.CalculateDirectorySize(folder.FullPath));
            folder.SetComputedSize(size);
            _reportStatus($"{folder.Name}：{Formats.Size(size)}");
        }
        catch (Exception ex)
        {
            _reportStatus($"计算大小失败：{ex.Message}");
        }
        finally
        {
            folder.IsCalculatingSize = false;
        }
    }

    /// <summary>计算当前视图中所有文件夹的总大小（Ctrl+点击“计算大小”）。</summary>
    public async Task CalculateAllFolderSizesAsync()
    {
        var folders = ItemsView?.OfType<FileItem>()
            .Where(item => item.ShowSizeAction)
            .ToList() ?? new List<FileItem>();

        if (folders.Count == 0)
        {
            _reportStatus("当前没有需要计算大小的文件夹");
            return;
        }

        _reportStatus($"正在计算 {folders.Count} 个文件夹的大小…");

        long totalSize = 0;
        var completed = 0;
        var failed = 0;

        foreach (var folder in folders)
        {
            folder.IsCalculatingSize = true;

            try
            {
                var size = await Task.Run(() => FileSystemService.CalculateDirectorySize(folder.FullPath));
                folder.SetComputedSize(size);
                totalSize += size;
                completed++;
            }
            catch
            {
                failed++;
            }
            finally
            {
                folder.IsCalculatingSize = false;
            }
        }

        var message = $"已计算 {completed} 个文件夹，合计 {Formats.Size(totalSize)}";
        if (failed > 0) message += $"，{failed} 个计算失败";
        _reportStatus(message);
    }

    /// <summary>首次显示该标签时加载目录内容；重复调用复用同一个加载任务。</summary>
    public Task EnsureLoadedAsync()
    {
        if (_hasLoaded) return Task.CompletedTask;
        return _loadTask ??= LoadOnceAsync();
    }

    private async Task LoadOnceAsync()
    {
        try
        {
            await NavigateAsync(CurrentPath, addHistory: false);
        }
        finally
        {
            if (!_hasLoaded) _loadTask = null;
        }
    }

    public async Task NavigateAsync(string path, bool addHistory = true, bool preserveFilter = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        if (FileSystemService.IsMyComputerPath(path))
        {
            NavigateToMyComputer(addHistory, preserveFilter);
            return;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
        }
        catch
        {
            _reportStatus("路径格式无效");
            return;
        }

        if (!Directory.Exists(fullPath))
        {
            _reportStatus($"找不到文件夹：{fullPath}");
            return;
        }

        _loadCts?.Cancel();
        _searchCts?.Cancel();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        IsLoading = true;

        try
        {
            var items = await Task.Run(
                () => FileSystemService.Enumerate(fullPath, _settings.ShowHidden, cts.Token), cts.Token);

            if (cts.IsCancellationRequested) return;

            CurrentPath = fullPath;
            PathInput = fullPath;
            Title = FileSystemService.GetDisplayName(fullPath);
            DriveInfoText = FileSystemService.GetDriveInfoText(fullPath);
            _directoryStamp = FileSystemService.GetDirectoryStamp(fullPath);
            IsSearchActive = false;
            SearchInput = string.Empty;
            SearchSummary = string.Empty;

            if (!preserveFilter) FilterText = string.Empty;

            ReplaceItems(items);
            UpdateBreadcrumbs();
            ApplySavedViewMode();

            if (addHistory) AddHistory(fullPath);

            _hasLoaded = true;
            NotifyNavigationState();
            StartLoadIcons(items);
        }
        catch (OperationCanceledException)
        {
            // 导航被新的请求取代
        }
        catch (Exception ex)
        {
            _reportStatus($"打开文件夹失败：{ex.Message}");
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts)) IsLoading = false;
        }
    }

    private void NavigateToMyComputer(bool addHistory, bool preserveFilter)
    {
        _loadCts?.Cancel();
        _searchCts?.Cancel();

        CurrentPath = FileSystemService.MyComputerPath;
        PathInput = "我的电脑";
        Title = "我的电脑";
        DriveInfoText = string.Empty;
        _directoryStamp = DateTime.MinValue;
        IsSearchActive = false;
        SearchInput = string.Empty;
        SearchSummary = string.Empty;

        if (!preserveFilter) FilterText = string.Empty;

        var items = FileSystemService.EnumerateMyComputer();
        ReplaceItems(items);
        UpdateBreadcrumbs();
        ApplySavedViewMode();

        if (addHistory) AddHistory(CurrentPath);

        _hasLoaded = true;
        NotifyNavigationState();
        StartLoadIcons(items);
    }

    public async Task RefreshAsync()
    {
        if (IsLoading) return;

        if (IsSearchActive && !string.IsNullOrWhiteSpace(SearchInput))
        {
            await RunSearchAsync(SearchInput);
            return;
        }

        await NavigateAsync(CurrentPath, addHistory: false, preserveFilter: true);
    }

    /// <summary>递归搜索当前目录及其所有子目录。</summary>
    public async Task ApplySearchAsync(string? query)
    {
        query = query?.Trim() ?? string.Empty;

        if (query.Length == 0)
        {
            if (!IsSearchActive) return;

            IsSearchActive = false;
            SearchSummary = string.Empty;
            await NavigateAsync(CurrentPath, addHistory: false, preserveFilter: true);
            return;
        }

        await RunSearchAsync(query);
    }

    private async Task RunSearchAsync(string query)
    {
        if (IsMyComputer) return;

        _searchCts?.Cancel();
        _searchCts?.Dispose();

        var cts = new CancellationTokenSource();
        _searchCts = cts;

        IsLoading = true;
        var root = CurrentPath;

        try
        {
            var items = await Task.Run(() => SearchRecursive(root, query, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;

            IsSearchActive = true;
            SearchSummary = $"“{query}” · {items.Count} 项结果";
            ReplaceItems(items);
            StartLoadIcons(items);
            NotifyNavigationState();
            _reportStatus($"搜索“{query}”找到 {items.Count} 项");
        }
        catch (OperationCanceledException)
        {
            // 输入变化导致搜索被取消
        }
        catch (Exception ex)
        {
            _reportStatus($"搜索失败：{ex.Message}");
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts)) IsLoading = false;
        }
    }

    private List<FileItem> SearchRecursive(string root, string query, CancellationToken cancellationToken)
    {
        const int maxResults = 2000;
        var results = new List<FileItem>(64);
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = _settings.ShowHidden ? 0 : FileAttributes.Hidden | FileAttributes.System
        };

        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0 && results.Count < maxResults)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directory = pending.Pop();
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options);
            }
            catch
            {
                continue;
            }

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var isDirectory = entry is DirectoryInfo || (entry.Attributes & FileAttributes.Directory) != 0;
                var isReparse = (entry.Attributes & FileAttributes.ReparsePoint) != 0;

                if (isDirectory && !isReparse)
                {
                    pending.Push(entry.FullName);
                }

                if (!entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

                long size = 0;
                if (!isDirectory && entry is FileInfo file)
                {
                    try
                    {
                        size = file.Length;
                    }
                    catch
                    {
                        size = 0;
                    }
                }

                DateTime modified;
                try
                {
                    modified = entry.LastWriteTime;
                }
                catch
                {
                    modified = DateTime.MinValue;
                }

                var relative = Path.GetRelativePath(root, entry.FullName);
                results.Add(new FileItem(
                    entry.FullName, isDirectory, size, modified, entry.Attributes, relative));

                if (results.Count >= maxResults) break;
            }
        }

        return results;
    }

    public async Task AutoRefreshAsync()
    {
        if (IsLoading || IsMyComputer) return;
        if (FileSystemService.GetDirectoryStamp(CurrentPath) == _directoryStamp) return;
        await NavigateAsync(CurrentPath, addHistory: false, preserveFilter: true);
    }

    public void UpdateSelection(IReadOnlyList<FileItem> items)
    {
        SelectedItems = items;
        SelectedCount = items.Count;
        SelectedItem = items.Count > 0 ? items[0] : null;

        var fileSize = items.Where(item => !item.IsDirectory).Sum(item => item.Size);
        SelectionSummary = items.Count switch
        {
            0 => string.Empty,
            1 => items[0].IsDirectory
                ? "已选择 1 个文件夹"
                : $"已选择 1 个文件 · {Formats.Size(fileSize)}",
            _ => $"已选择 {items.Count} 项 · {Formats.Size(fileSize)}"
        };
    }

    public void SetSort(SortKey key, bool descending)
    {
        SortKey = key;
        SortDescending = descending;

        var view = ItemsView;
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(DataGridSortDescription.FromComparer(
            new FileItemComparer(key, descending), ListSortDirection.Ascending));
        view.Refresh();
    }

    public void Open(FileItem? item)
    {
        item ??= SelectedItem;
        if (item is null) return;

        if (item.IsDirectory)
        {
            _ = NavigateAsync(item.FullPath);
            return;
        }

        try
        {
            ShellService.Open(item.FullPath);
        }
        catch (Exception ex)
        {
            _reportStatus($"无法打开文件：{ex.Message}");
        }
    }

    public void OpenWith(FileItem? item)
    {
        item ??= SelectedItem;
        if (item is null || item.IsDirectory) return;

        try
        {
            ShellService.OpenWith(item.FullPath);
        }
        catch (Exception ex)
        {
            _reportStatus($"打开方式失败：{ex.Message}");
        }
    }

    public void ShowProperties(FileItem? item)
    {
        item ??= SelectedItem;
        if (item is null) return;
        ShellService.ShowProperties(item.FullPath);
    }

    public void CopySelection()
    {
        if (SelectedItems.Count == 0) return;
        var paths = SelectedItems.Select(item => item.FullPath).ToList();
        FileClipboard.Set(paths, cut: false);
        _reportStatus("已复制");
    }

    public void CutSelection()
    {
        if (SelectedItems.Count == 0) return;
        var paths = SelectedItems.Select(item => item.FullPath).ToList();
        FileClipboard.Set(paths, cut: true);
        _reportStatus("已剪切");
    }

    public async Task PasteAsync()
    {
        if (!FileClipboard.HasFiles) return;

        var paths = FileClipboard.Paths.ToList();
        var cut = FileClipboard.IsCut;

        try
        {
            // 检查目标文件夹中是否存在同名项目，让用户决定覆盖还是保留副本
            var conflicts = paths
                .Where(path => File.Exists(Path.Combine(CurrentPath, Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar))))
                               || Directory.Exists(Path.Combine(CurrentPath, Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)))))
                .ToList();

            var resolution = PasteConflictResolution.Rename;
            if (conflicts.Count > 0)
            {
                var names = string.Join(Environment.NewLine,
                    conflicts.Take(6).Select(path => Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar))));
                var more = conflicts.Count > 6 ? $"{Environment.NewLine}…等 {conflicts.Count} 个项目" : string.Empty;
                var message = $"目标文件夹中已存在 {conflicts.Count} 个同名项目：{Environment.NewLine}{names}{more}{Environment.NewLine}{Environment.NewLine}请选择处理方式。";

                resolution = await DialogService.ResolvePasteConflictAsync(message);
                if (resolution == PasteConflictResolution.Cancel)
                {
                    _reportStatus("已取消粘贴");
                    return;
                }
            }

            _reportStatus("正在粘贴…");

            await FileOperations.PasteAsync(
                paths, cut, CurrentPath, _reportStatus, cancellationToken: default, conflict: resolution);

            if (cut) FileClipboard.Clear();

            _reportStatus(conflicts.Count > 0 && resolution == PasteConflictResolution.Rename
                ? "已粘贴为副本"
                : "已粘贴");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _reportStatus($"粘贴失败：{ex.Message}");
        }
    }

    public async Task CopyPathAsync()
    {
        var text = SelectedItem?.FullPath ?? CurrentPath;
        var clipboard = AppServices.Clipboard;

        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }

        _reportStatus("路径已复制到剪贴板");
    }

    public async Task NewFolderAsync()
    {
        if (IsMyComputer)
        {
            _reportStatus("请先进入具体文件夹");
            return;
        }

        try
        {
            var target = FileOperations.GetUniquePath(Path.Combine(CurrentPath, "新建文件夹"), isDirectory: true);
            Directory.CreateDirectory(target);
            await RefreshAsync();
            StartInlineRename(target);
        }
        catch (Exception ex)
        {
            _reportStatus($"新建文件夹失败：{ex.Message}");
        }
    }

    /// <summary>新建常用类型的空文件（.zip 为空压缩包），创建后直接进入名称编辑。</summary>
    public async Task NewFileAsync(string extension, string defaultName)
    {
        if (IsMyComputer)
        {
            _reportStatus("请先进入具体文件夹");
            return;
        }

        if (!extension.StartsWith('.')) extension = "." + extension;

        var name = Path.HasExtension(defaultName) ? defaultName : defaultName + extension;

        try
        {
            var target = FileOperations.GetUniquePath(Path.Combine(CurrentPath, name), isDirectory: false);
            FileOperations.CreateFile(target, extension);
            await RefreshAsync();
            StartInlineRename(target);
        }
        catch (Exception ex)
        {
            _reportStatus($"新建文件失败：{ex.Message}");
        }
    }

    /// <summary>在文件列表中定位新建项，并开始内联重命名。</summary>
    private void StartInlineRename(string fullPath)
    {
        var item = ItemsView?.OfType<FileItem>().FirstOrDefault(candidate =>
            string.Equals(candidate.FullPath, fullPath, StringComparison.OrdinalIgnoreCase));
        if (item is null) return;

        item.RenameText = item.Name;
        item.IsRenaming = true;
        _reportStatus($"已创建：{item.Name}，请输入名称");
        RenameRequested?.Invoke(item);
    }

    /// <summary>当前正在内联重命名的项目。</summary>
    public FileItem? RenamingItem => ItemsView?.OfType<FileItem>().FirstOrDefault(item => item.IsRenaming);

    /// <summary>提交文件列表中的内联重命名。</summary>
    public async Task CommitInlineRenameAsync(FileItem item)
    {
        if (!item.IsRenaming) return;

        item.IsRenaming = false;

        var name = (item.RenameText ?? string.Empty).Trim();
        if (name.Length == 0 || string.Equals(name, item.Name, StringComparison.Ordinal)) return;

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            _reportStatus("名称包含非法字符");
            return;
        }

        var directory = Path.GetDirectoryName(item.FullPath);
        if (string.IsNullOrEmpty(directory)) return;

        var target = Path.Combine(directory, name);
        if (string.Equals(target, item.FullPath, StringComparison.OrdinalIgnoreCase)) return;

        try
        {
            if (File.Exists(target) || Directory.Exists(target))
            {
                _reportStatus("同名文件或文件夹已存在");
                return;
            }

            if (item.IsDirectory) Directory.Move(item.FullPath, target);
            else File.Move(item.FullPath, target);

            _reportStatus("重命名完成");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _reportStatus($"重命名失败：{ex.Message}");
        }
    }

    /// <summary>新建指向指定目标的快捷方式。</summary>
    public async Task NewShortcutAsync()
    {
        if (IsMyComputer)
        {
            _reportStatus("请先进入具体文件夹");
            return;
        }

        var initialTarget = SelectedItem?.FullPath ?? CurrentPath;
        var target = await DialogService.PromptAsync(
            "新建快捷方式", "输入快捷方式指向的目标路径", initialTarget, allowPath: true);
        if (string.IsNullOrWhiteSpace(target)) return;

        target = target.Trim().Trim('"');
        if (!File.Exists(target) && !Directory.Exists(target))
        {
            _reportStatus("目标路径不存在");
            return;
        }

        try
        {
            string shortcutName;
            if (Directory.Exists(target))
            {
                var folderName = new DirectoryInfo(target).Name;
                shortcutName = string.IsNullOrWhiteSpace(folderName) ? "新建快捷方式" : folderName;
            }
            else
            {
                shortcutName = Path.GetFileNameWithoutExtension(target) + " - 快捷方式";
            }

            var lnk = FileOperations.GetUniquePath(
                Path.Combine(CurrentPath, shortcutName + ".lnk"), isDirectory: false);
            FileOperations.CreateShortcut(lnk, target);
            _reportStatus($"已创建快捷方式：{Path.GetFileName(lnk)}");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _reportStatus($"新建快捷方式失败：{ex.Message}");
        }
    }

    public async Task RenameAsync()
    {
        var item = SelectedItem;
        if (item is null) return;

        var name = await DialogService.PromptAsync("重命名", "输入新的名称", item.Name);
        if (string.IsNullOrWhiteSpace(name)) return;

        name = name.Trim();
        if (string.Equals(name, item.Name, StringComparison.Ordinal)) return;

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            _reportStatus("名称包含非法字符");
            return;
        }

        try
        {
            var target = Path.Combine(CurrentPath, name);
            if (File.Exists(target) || Directory.Exists(target))
            {
                _reportStatus("同名文件或文件夹已存在");
                return;
            }

            if (item.IsDirectory) Directory.Move(item.FullPath, target);
            else File.Move(item.FullPath, target);

            _reportStatus("重命名完成");
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _reportStatus($"重命名失败：{ex.Message}");
        }
    }

    public async Task DeleteAsync()
    {
        if (SelectedItems.Count == 0) return;

        var count = SelectedItems.Count;
        var confirmed = await DialogService.ConfirmAsync(
            "删除项目",
            count == 1 ? $"确定将「{SelectedItems[0].Name}」移到回收站吗？" : $"确定将选中的 {count} 个项目移到回收站吗？",
            "移到回收站",
            danger: true);

        if (!confirmed) return;

        var paths = SelectedItems.Select(item => item.FullPath).ToList();
        _reportStatus("正在删除…");

        var success = await Task.Run(() => ShellService.DeleteToRecycleBin(paths));
        _reportStatus(success ? $"已将 {paths.Count} 个项目移到回收站" : "删除失败或已取消");
        await RefreshAsync();
    }

    public async Task DeletePermanentlyAsync()
    {
        if (SelectedItems.Count == 0) return;

        var count = SelectedItems.Count;
        var confirmed = await DialogService.ConfirmAsync(
            "永久删除",
            $"确定永久删除选中的 {count} 个项目吗？此操作不可恢复。",
            "永久删除",
            danger: true);

        if (!confirmed) return;

        var paths = SelectedItems.Select(item => item.FullPath).ToList();
        await Task.Run(() => FileOperations.DeletePermanently(paths));
        _reportStatus($"已永久删除 {paths.Count} 个项目");
        await RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(CanNavigateBack))]
    private async Task BackAsync()
    {
        if (!CanGoBack) return;
        _historyIndex--;
        await NavigateAsync(_history[_historyIndex], addHistory: false);
        NotifyNavigationState();
    }

    [RelayCommand(CanExecute = nameof(CanNavigateForward))]
    private async Task ForwardAsync()
    {
        if (!CanGoForward) return;
        _historyIndex++;
        await NavigateAsync(_history[_historyIndex], addHistory: false);
        NotifyNavigationState();
    }

    [RelayCommand(CanExecute = nameof(CanNavigateUp))]
    private async Task UpAsync()
    {
        if (IsMyComputer) return;

        var parent = Directory.GetParent(CurrentPath)?.FullName;
        await NavigateAsync(parent ?? FileSystemService.MyComputerPath);
    }

    [RelayCommand]
    private Task Refresh() => RefreshAsync();

    [RelayCommand]
    private Task NewFolder() => NewFolderAsync();

    [RelayCommand]
    private Task Rename() => RenameAsync();

    [RelayCommand]
    private Task Delete() => DeleteAsync();

    [RelayCommand]
    private Task DeletePermanently() => DeletePermanentlyAsync();

    [RelayCommand]
    private void Copy() => CopySelection();

    [RelayCommand]
    private void Cut() => CutSelection();

    [RelayCommand]
    private Task Paste() => PasteAsync();

    [RelayCommand]
    private Task CopyPath() => CopyPathAsync();

    [RelayCommand]
    private void OpenSelected() => Open(null);

    private bool CanNavigateBack() => CanGoBack;

    private bool CanNavigateForward() => CanGoForward;

    private bool CanNavigateUp() => CanGoUp;

    private DataGridCollectionView CreateView(IReadOnlyList<FileItem> items)
    {
        var view = new DataGridCollectionView(items);
        view.Filter = FilterPredicate;
        view.SortDescriptions.Add(DataGridSortDescription.FromComparer(
            new FileItemComparer(SortKey, SortDescending), ListSortDirection.Ascending));
        return view;
    }

    private void ReplaceItems(IReadOnlyList<FileItem> items)
    {
        var view = CreateView(items);
        ItemsView = view;
        ItemCount = view.Count;

        SelectedItems = Array.Empty<FileItem>();
        SelectedCount = 0;
        SelectionSummary = string.Empty;
        SelectedItem = null;
    }

    partial void OnFilterTextChanged(string value)
    {
        if (ItemsView is null) return;
        ItemsView.Refresh();
        ItemCount = ItemsView.Count;
    }

    private bool FilterPredicate(object item)
    {
        if (item is not FileItem file) return false;

        var text = FilterText;
        if (string.IsNullOrWhiteSpace(text)) return true;

        return file.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }

    private void UpdateBreadcrumbs()
    {
        Breadcrumbs.Clear();

        if (IsMyComputer)
        {
            Breadcrumbs.Add(new BreadcrumbItem("我的电脑", FileSystemService.MyComputerPath, false, true));
            return;
        }

        var root = Path.GetPathRoot(CurrentPath);
        if (string.IsNullOrEmpty(root)) return;

        var segments = new List<(string Name, string Path)>
        {
            (root.TrimEnd(Path.DirectorySeparatorChar), root)
        };

        var relative = CurrentPath[root.Length..].Trim(Path.DirectorySeparatorChar);
        if (!string.IsNullOrEmpty(relative))
        {
            var current = root;
            foreach (var part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                segments.Add((part, current));
            }
        }

        for (var i = 0; i < segments.Count; i++)
        {
            Breadcrumbs.Add(new BreadcrumbItem(
                segments[i].Name, segments[i].Path, i > 0, i == segments.Count - 1));
        }
    }

    private void AddHistory(string path)
    {
        if (_historyIndex >= 0 && _historyIndex < _history.Count - 1)
        {
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
        }

        if (_history.Count == 0 || !string.Equals(_history[^1], path, StringComparison.OrdinalIgnoreCase))
        {
            _history.Add(path);
        }

        _historyIndex = _history.Count - 1;
    }

    private void NotifyNavigationState()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        OnPropertyChanged(nameof(CanGoUp));

        BackCommand.NotifyCanExecuteChanged();
        ForwardCommand.NotifyCanExecuteChanged();
        UpCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadIconsAsync(IReadOnlyList<FileItem> items, CancellationToken cancellationToken)
    {
        var counter = 0;
        var iconSize = IconPixelSize;

        foreach (var item in items)
        {
            if (cancellationToken.IsCancellationRequested) return;

            item.Icon = item.IsDrive
                ? ShellIconService.GetExactIcon(item.FullPath, isDirectory: true, iconSize)
                : ShellIconService.GetIcon(item.FullPath, item.IsDirectory, iconSize);

            if (++counter % 32 == 0)
            {
                await Task.Delay(1, cancellationToken);
            }
        }
    }

    private void StartLoadIcons(IReadOnlyList<FileItem> items)
    {
        _iconCts?.Cancel();
        _iconCts?.Dispose();

        var cts = new CancellationTokenSource();
        _iconCts = cts;

        if (items.Count > 0) _ = LoadIconsAsync(items, cts.Token);
    }

    private void ReloadIcons()
    {
        var items = ItemsView?.Cast<FileItem>().ToList();
        if (items is null || items.Count == 0) return;

        StartLoadIcons(items);
    }

    /// <summary>把拖入的文件/文件夹复制或移动到目标目录。</summary>
    public async Task TransferAsync(IReadOnlyList<string> sources, string targetDirectory, bool copy)
    {
        if (sources.Count == 0) return;

        string target;
        try
        {
            target = Path.GetFullPath(targetDirectory).TrimEnd(Path.DirectorySeparatorChar);
        }
        catch
        {
            return;
        }

        if (!Directory.Exists(target)) return;

        var separator = Path.DirectorySeparatorChar;
        var valid = new List<string>();

        foreach (var source in sources)
        {
            string src;
            try
            {
                src = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar);
            }
            catch
            {
                continue;
            }

            if (string.IsNullOrEmpty(src)) continue;
            if (!File.Exists(src) && !Directory.Exists(src)) continue;
            if (string.Equals(src, target, StringComparison.OrdinalIgnoreCase)) continue;
            if (target.StartsWith(src + separator, StringComparison.OrdinalIgnoreCase)) continue;
            if (!copy && string.Equals(Path.GetDirectoryName(src), target, StringComparison.OrdinalIgnoreCase)) continue;

            valid.Add(src);
        }

        if (valid.Count == 0)
        {
            _reportStatus(copy ? "没有可复制的项目" : "项目已位于目标文件夹中");
            return;
        }

        _reportStatus(copy ? "正在复制…" : "正在移动…");

        try
        {
            var message = await FileOperations.PasteAsync(valid, cut: !copy, target, _reportStatus);
            _reportStatus(message);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _reportStatus($"拖拽操作失败：{ex.Message}");
        }
    }

    public void Dispose()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _searchCts?.Cancel();
        _searchCts?.Dispose();
    }
}

internal sealed class FileItemComparer : IComparer
{
    private readonly SortKey _key;
    private readonly bool _descending;

    public FileItemComparer(SortKey key, bool descending)
    {
        _key = key;
        _descending = descending;
    }

    public int Compare(object? x, object? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is not FileItem left) return -1;
        if (y is not FileItem right) return 1;

        if (left.IsDirectory != right.IsDirectory)
        {
            return left.IsDirectory ? -1 : 1;
        }

        var result = _key switch
        {
            SortKey.Modified => left.Modified.CompareTo(right.Modified),
            SortKey.Type => string.Compare(left.TypeText, right.TypeText, StringComparison.CurrentCultureIgnoreCase),
            SortKey.Size => left.Size.CompareTo(right.Size),
            _ => string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase)
        };

        if (_descending) result = -result;

        if (result == 0)
        {
            result = string.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        return result;
    }
}
