using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using BkysFiles.Models;
using BkysFiles.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BkysFiles.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _autoRefreshTimer;

    private DispatcherTimer? _statusTimer;
    private DirectoryViewModel? _observedTab;
    private bool _refreshing;

    public MainWindowViewModel(AppSettings settings)
    {
        _settings = settings;

        Preview = new PreviewViewModel();
        LeftPane = new PaneViewModel("左", settings, SetStatus);
        RightPane = new PaneViewModel("右", settings, SetStatus);
        ActivePane = LeftPane;
        LeftPane.IsActive = true;

        IsDualPane = settings.DualPane;
        IsPreviewVisible = settings.PreviewVisible;

        ShortcutService.EnsureDefaults(settings);
        ThemeMode = NormalizeTheme(settings.Theme);

        foreach (var definition in ShortcutService.Definitions)
        {
            ShortcutEntries.Add(new ShortcutEntryViewModel(definition, settings, PersistSettings));
        }

        ThemeService.Apply(settings.Theme);

        LeftPane.PropertyChanged += OnPanePropertyChanged;
        RightPane.PropertyChanged += OnPanePropertyChanged;

        Favorites.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFavorites));
            OnPropertyChanged(nameof(HasNoFavorites));
        };

        NetworkLocations.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasNoNetworkLocations));
        };

        FileClipboard.Changed += () => OnPropertyChanged(nameof(CanPaste));

        _autoRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _autoRefreshTimer.Tick += OnAutoRefreshTick;
    }

    public AppSettings Settings => _settings;

    public PreviewViewModel Preview { get; }

    public ObservableCollection<SidebarItem> QuickAccess { get; } = new();

    public ObservableCollection<SidebarItem> Favorites { get; } = new();

    public bool HasFavorites => Favorites.Count > 0;

    public bool HasNoFavorites => Favorites.Count == 0;

    /// <summary>用户添加的网络位置（UNC 路径）。</summary>
    public ObservableCollection<SidebarItem> NetworkLocations { get; } = new();

    public bool HasNoNetworkLocations => NetworkLocations.Count == 0;

    /// <summary>剪贴板中是否有可粘贴的项目。</summary>
    public bool CanPaste => FileClipboard.HasFiles;

    public ObservableCollection<SidebarItem> Drives { get; } = new();

    public ObservableCollection<ShortcutEntryViewModel> ShortcutEntries { get; } = new();

    [ObservableProperty]
    private PaneViewModel _leftPane;

    [ObservableProperty]
    private PaneViewModel _rightPane;

    [ObservableProperty]
    private PaneViewModel _activePane;

    [ObservableProperty]
    private bool _isDualPane;

    [ObservableProperty]
    private bool _isPreviewVisible;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isStatusVisible;

    // 更新状态
    private ReleaseInfo? _latestRelease;
    private string? _downloadedExePath;

    [ObservableProperty]
    private string _latestVersionText = string.Empty;

    [ObservableProperty]
    private string _updateStatusText = "尚未检查更新";

    [ObservableProperty]
    private bool _hasUpdate;

    [ObservableProperty]
    private bool _isCheckingUpdate;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private double _downloadProgress;

    public string CurrentVersionText => $"v{UpdateService.CurrentVersionText}";

    /// <summary>侧边栏左下角的环境与版本信息。</summary>
    public string FooterVersionText => $"Avalonia 11 · .NET 10 · v{UpdateService.CurrentVersionText}";

    /// <summary>启动时自动检查更新。</summary>
    public bool AutoCheckUpdate
    {
        get => _settings.AutoCheckUpdate;
        set
        {
            if (_settings.AutoCheckUpdate == value) return;

            _settings.AutoCheckUpdate = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
        }
    }

    public DirectoryViewModel? ActiveTab => ActivePane?.ActiveTab;

    public bool ShowHidden
    {
        get => _settings.ShowHidden;
        set
        {
            if (_settings.ShowHidden == value) return;

            _settings.ShowHidden = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
            _ = RefreshAllTabsAsync();
            SetStatus(value ? "已显示隐藏文件" : "已隐藏隐藏和系统文件");
        }
    }

    public bool AutoRefresh
    {
        get => _settings.AutoRefresh;
        set
        {
            if (_settings.AutoRefresh == value) return;

            _settings.AutoRefresh = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
            SetStatus(value ? "已开启自动刷新" : "已关闭自动刷新");
        }
    }

    public bool ShowIconSize
    {
        get => _settings.ShowIconSize;
        set
        {
            if (_settings.ShowIconSize == value) return;

            _settings.ShowIconSize = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
            ApplyViewSettingsToTabs();
        }
    }

    public bool ShowIconDate
    {
        get => _settings.ShowIconDate;
        set
        {
            if (_settings.ShowIconDate == value) return;

            _settings.ShowIconDate = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
            ApplyViewSettingsToTabs();
        }
    }

    public bool IsDetailsMode => _settings.ViewMode == "Details";

    public bool IsMediumIconsMode => _settings.ViewMode == "Medium";

    public bool IsLargeIconsMode => _settings.ViewMode == "Large";

    public bool DoubleClickBlankUp
    {
        get => _settings.DoubleClickBlankUp;
        set
        {
            if (_settings.DoubleClickBlankUp == value) return;

            _settings.DoubleClickBlankUp = value;
            SettingsService.Save(_settings);
            OnPropertyChanged();
            SetStatus(value ? "已开启双击空白处返回上一级" : "已关闭双击空白处返回上一级");
        }
    }

    public bool IsDoubleClickOpen => _settings.OpenMode != "Single";

    public bool IsSingleClickOpen => _settings.OpenMode == "Single";

    /// <summary>注册为默认文件管理器（双击文件夹由 bkysfiles 打开）。</summary>
    public bool IsDefaultFileManagerEnabled
    {
        get => ShellIntegrationService.IsDefaultFileManagerEnabled();
        set
        {
            if (value == IsDefaultFileManagerEnabled) return;

            ShellIntegrationService.SetDefaultFileManager(value);
            OnPropertyChanged();
            SetStatus(value ? "已设为默认文件管理器" : "已取消默认文件管理器");
        }
    }

    /// <summary>注册 Win+E：写入开机自启并拦截系统快捷键。</summary>
    public bool IsWinEEnabled
    {
        get => ShellIntegrationService.IsWinEEnabled();
        set
        {
            if (value == IsWinEEnabled) return;

            ShellIntegrationService.SetWinE(value);

            if (value)
            {
                GlobalHotkeyService.Install(AppServices.ActivateMainWindow);
                SetStatus("已注册 Win+E：开机自启常驻后台，按 Win+E 打开 bkysfiles");
            }
            else
            {
                GlobalHotkeyService.Uninstall();
                SetStatus("已取消 Win+E 注册");
            }

            OnPropertyChanged();
        }
    }

    /// <summary>在右键菜单添加“在 bkysfiles 中打开”。</summary>
    public bool IsContextMenuEnabled
    {
        get => ShellIntegrationService.IsContextMenuEnabled();
        set
        {
            if (value == IsContextMenuEnabled) return;

            ShellIntegrationService.SetContextMenu(value);
            OnPropertyChanged();
            SetStatus(value ? "已添加“在 bkysfiles 中打开”右键菜单" : "已移除“在 bkysfiles 中打开”右键菜单");
        }
    }

    [ObservableProperty]
    private string _themeMode = "Default";

    [ObservableProperty]
    private bool _isSettingsOpen;

    public bool IsLightTheme => ThemeMode == "Light";

    public bool IsDarkTheme => ThemeMode == "Dark";

    public bool IsSystemTheme => ThemeMode == "Default";

    partial void OnThemeModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsSystemTheme));
    }

    public async Task InitializeAsync(string? startupPath = null)
    {
        var leftPaths = string.IsNullOrWhiteSpace(startupPath)
            ? GetStartupPaths(_settings.LeftTabs)
            : new List<string> { startupPath };
        var leftActive = string.IsNullOrWhiteSpace(startupPath) ? _settings.LeftActiveTab : 0;

        // 双栏并行加载，先显示各栏当前标签；其余标签在首次激活时再加载
        await Task.WhenAll(
            LeftPane.InitializeAsync(leftPaths, leftActive),
            RightPane.InitializeAsync(GetStartupPaths(_settings.RightTabs), _settings.RightActiveTab));

        var useRightPane = IsDualPane && _settings.ActivePane == 1;
        SetActivePane(useRightPane ? RightPane : LeftPane);
        SubscribeActiveTab();
        UpdatePreview();

        _autoRefreshTimer.Start();

        // 侧边栏（含磁盘容量查询）与图标在首屏内容显示后再加载
        LoadSidebar();
        _ = LoadSidebarIconsAsync();
    }

    public void SetActivePane(PaneViewModel pane)
    {
        if (pane is null || ReferenceEquals(ActivePane, pane)) return;
        if (!IsDualPane && ReferenceEquals(pane, RightPane)) return;

        LeftPane.IsActive = ReferenceEquals(LeftPane, pane);
        RightPane.IsActive = ReferenceEquals(RightPane, pane);

        ActivePane = pane;
        SubscribeActiveTab();
        OnPropertyChanged(nameof(ActiveTab));
        UpdatePreview();
    }

    public void NavigateActive(string path)
    {
        var pane = ActivePane;
        var tab = pane?.ActiveTab ?? pane?.Tabs.FirstOrDefault();
        if (tab is null) return;

        if (pane is not null && pane.ActiveTab is null)
        {
            pane.ActiveTab = tab;
        }

        _ = tab.NavigateAsync(path);
    }

    /// <summary>在活动栏新建标签并打开收藏目录。</summary>
    public void OpenFavoriteInNewTab(SidebarItem? item)
    {
        if (item is null || ActivePane is null) return;
        _ = ActivePane.AddTabAsync(item.Path);
    }

    public void SetStatus(string message)
    {
        StatusMessage = message;
        IsStatusVisible = !string.IsNullOrEmpty(message);

        _statusTimer?.Stop();
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer?.Stop();
            IsStatusVisible = false;
        };
        _statusTimer.Start();
    }

    public void SaveState(Window window)
    {
        _settings.LeftTabs = LeftPane.Tabs.Select(tab => tab.CurrentPath).ToList();
        _settings.RightTabs = RightPane.Tabs.Select(tab => tab.CurrentPath).ToList();
        _settings.LeftActiveTab = Math.Max(0, LeftPane.ActiveTab is null ? 0 : LeftPane.Tabs.IndexOf(LeftPane.ActiveTab));
        _settings.RightActiveTab = Math.Max(0, RightPane.ActiveTab is null ? 0 : RightPane.Tabs.IndexOf(RightPane.ActiveTab));
        _settings.ActivePane = IsDualPane && ReferenceEquals(ActivePane, RightPane) ? 1 : 0;
        _settings.DualPane = IsDualPane;
        _settings.PreviewVisible = IsPreviewVisible;
        _settings.Favorites = Favorites.Select(item => item.Path).ToList();
        _settings.NetworkLocations = NetworkLocations.Select(item => item.Path).ToList();

        if (window.WindowState == WindowState.Normal)
        {
            _settings.WindowWidth = window.Width;
            _settings.WindowHeight = window.Height;
            _settings.WindowX = window.Position.X;
            _settings.WindowY = window.Position.Y;
        }

        _settings.WindowMaximized = window.WindowState == WindowState.Maximized;
        SettingsService.Save(_settings);
    }

    [RelayCommand]
    private void ToggleDualPane()
    {
        IsDualPane = !IsDualPane;

        if (!IsDualPane)
        {
            SetActivePane(LeftPane);
        }

        _settings.DualPane = IsDualPane;
        SettingsService.Save(_settings);
    }

    [RelayCommand]
    private void TogglePreview()
    {
        IsPreviewVisible = !IsPreviewVisible;
        _settings.PreviewVisible = IsPreviewVisible;
        SettingsService.Save(_settings);
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        _settings.Theme = ThemeService.Toggle();
        ThemeMode = NormalizeTheme(_settings.Theme);
        SettingsService.Save(_settings);
        SetStatus(_settings.Theme == "Dark" ? "已切换到深色主题" : "已切换到浅色主题");
    }

    [RelayCommand]
    private void SetTheme(string? mode)
    {
        var normalized = NormalizeTheme(mode);
        _settings.Theme = normalized;
        ThemeMode = normalized;
        ThemeService.Apply(normalized);
        SettingsService.Save(_settings);
        SetStatus(normalized switch
        {
            "Dark" => "已切换到深色主题",
            "Light" => "已切换到浅色主题",
            _ => "已跟随系统主题"
        });
    }

    [RelayCommand]
    private void SetViewMode(string? mode)
    {
        _settings.ViewMode = mode switch
        {
            "Medium" => "Medium",
            "Large" => "Large",
            _ => "Details"
        };

        SettingsService.Save(_settings);
        OnPropertyChanged(nameof(IsDetailsMode));
        OnPropertyChanged(nameof(IsMediumIconsMode));
        OnPropertyChanged(nameof(IsLargeIconsMode));
        ApplyViewSettingsToTabs();
        SetStatus(_settings.ViewMode switch
        {
            "Large" => "已切换为大图标视图",
            "Medium" => "已切换为中等图标视图",
            _ => "已切换为详细列表视图"
        });
    }

    [RelayCommand]
    private void SetOpenMode(string? mode)
    {
        _settings.OpenMode = mode == "Single" ? "Single" : "Double";
        SettingsService.Save(_settings);
        OnPropertyChanged(nameof(IsDoubleClickOpen));
        OnPropertyChanged(nameof(IsSingleClickOpen));
        SetStatus(_settings.OpenMode == "Single" ? "已切换为单击打开" : "已切换为双击打开");
    }

    [RelayCommand]
    private void ResetShortcuts()
    {
        ShortcutService.ResetAll(_settings);

        foreach (var entry in ShortcutEntries)
        {
            entry.IsRecording = false;
            entry.Gesture = ShortcutService.GetGesture(_settings, entry.Id);
        }

        SettingsService.Save(_settings);
        SetStatus("快捷键已恢复默认");
    }

    [RelayCommand]
    private void OpenSettings() => IsSettingsOpen = true;

    [RelayCommand]
    private void CloseSettings()
    {
        IsSettingsOpen = false;

        foreach (var entry in ShortcutEntries)
        {
            entry.IsRecording = false;
        }
    }

    [RelayCommand]
    private void ToggleHidden() => ShowHidden = !ShowHidden;

    /// <summary>应用启动后自动检查更新，有新版本时弹出提示。</summary>
    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (!_settings.AutoCheckUpdate) return;
        if (_settings.UpdateRemindAfter is { } remind && DateTime.Now < remind) return;

        try
        {
            var release = await UpdateService.GetLatestAsync();
            if (release is null || !IsNewerVersion(release.Version)) return;
            if (string.Equals(_settings.SkippedUpdateVersion, release.Tag, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _latestRelease = release;
            LatestVersionText = release.Tag;
            HasUpdate = true;
            UpdateStatusText = $"发现新版本 {release.Tag}";

            var result = await DialogService.ShowUpdateAsync(CurrentVersionText, release.Tag, release.Notes);
            switch (result)
            {
                case "install":
                    await InstallUpdateAsync();
                    break;
                case "later":
                    _settings.UpdateRemindAfter = DateTime.Now.AddDays(7);
                    SettingsService.Save(_settings);
                    SetStatus("已设置 7 天后再次提醒更新");
                    break;
                case "skip":
                    _settings.SkippedUpdateVersion = release.Tag;
                    SettingsService.Save(_settings);
                    SetStatus($"已忽略版本 {release.Tag}");
                    break;
            }
        }
        catch
        {
            // 启动自动检查失败时静默忽略
        }
    }

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        if (IsCheckingUpdate) return;

        IsCheckingUpdate = true;
        UpdateStatusText = "正在检查更新…";
        try
        {
            var release = await UpdateService.GetLatestAsync();
            if (release is null)
            {
                HasUpdate = false;
                UpdateStatusText = "检查更新失败，请检查网络连接";
                return;
            }

            _latestRelease = release;
            LatestVersionText = release.Tag;

            if (IsNewerVersion(release.Version))
            {
                HasUpdate = true;
                UpdateStatusText = $"发现新版本 {release.Tag}";
            }
            else
            {
                HasUpdate = false;
                UpdateStatusText = "当前已是最新版本";
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    [RelayCommand]
    private async Task InstallUpdateAsync()
    {
        if (_latestRelease is null)
        {
            await CheckUpdateAsync();
            if (_latestRelease is null || !HasUpdate) return;
        }

        if (_downloadedExePath is null)
        {
            IsDownloadingUpdate = true;
            DownloadProgress = 0;
            UpdateStatusText = "正在下载更新…";
            SetStatus("正在下载更新…");

            try
            {
                var progress = new Progress<double>(value => DownloadProgress = value);
                _downloadedExePath = await UpdateService.DownloadAsync(_latestRelease, progress);
                DownloadProgress = 100;
                UpdateStatusText = "更新已下载完成";
                SetStatus("更新下载完成，等待安装");
            }
            catch (Exception ex)
            {
                UpdateStatusText = $"下载失败：{ex.Message}";
                SetStatus($"更新下载失败：{ex.Message}");
                return;
            }
            finally
            {
                IsDownloadingUpdate = false;
            }
        }

        var confirmed = await DialogService.ConfirmAsync(
            "安装更新",
            $"新版本 {_latestRelease.Tag} 已下载完成，是否立即重启并更新？",
            "立即更新");
        if (!confirmed)
        {
            SetStatus("更新已下载，稍后可点击“立即更新”安装");
            return;
        }

        UpdateService.ApplyUpdate(_downloadedExePath);
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    private static bool IsNewerVersion(Version version) => version > UpdateService.CurrentVersion;

    [RelayCommand]
    private void AddFavorite()
    {
        var tab = ActiveTab;
        if (tab is null) return;
        AddFavoritePath(tab.CurrentPath);
    }

    public bool AddFavoritePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return false;

        string full;
        try
        {
            full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        }
        catch
        {
            return false;
        }

        if (Favorites.Any(item =>
                string.Equals(
                    item.Path.TrimEnd(Path.DirectorySeparatorChar),
                    full,
                    StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus("该文件夹已在收藏夹中");
            return false;
        }

        var favorite = new SidebarItem(FileSystemService.GetDisplayName(full), full, "\uE735") { IsFavorite = true };
        try
        {
            favorite.Icon = ShellIconService.GetExactIcon(full, isDirectory: true);
        }
        catch
        {
            // 图标加载失败不影响收藏
        }

        Favorites.Add(favorite);
        PersistFavorites();
        SetStatus($"已收藏 {favorite.Name}");
        return true;
    }

    /// <summary>添加网络位置（UNC 目录）。</summary>
    public async Task AddNetworkLocationAsync()
    {
        var input = await DialogService.PromptAsync(
            "添加网络位置", @"输入网络文件夹路径，例如 \\server\share", "\\\\", allowPath: true);
        if (string.IsNullOrWhiteSpace(input)) return;

        var path = input.Trim().Trim('"').TrimEnd(Path.DirectorySeparatorChar);
        if (!path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length <= 2)
        {
            SetStatus(@"请输入以 \\ 开头的网络路径");
            return;
        }

        if (NetworkLocations.Any(item =>
                string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus("该网络位置已存在");
            return;
        }

        var accessible = await Task.Run(() => Directory.Exists(path));
        if (!accessible)
        {
            SetStatus("无法访问该网络位置，请检查路径或网络连接");
            return;
        }

        var item = new SidebarItem(FileSystemService.GetDisplayName(path), path, "\uE8CE");
        NetworkLocations.Add(item);
        PersistNetworkLocations();
        SetStatus($"已添加网络位置：{item.Name}");
    }

    /// <summary>映射网络驱动器，例如 Z: \\server\share。</summary>
    public async Task MapNetworkDriveAsync()
    {
        var freeLetter = FindFreeDriveLetter();
        var input = await DialogService.PromptAsync(
            "映射网络驱动器",
            @"输入 盘符: 网络路径，例如 Z: \\server\share",
            $"{freeLetter}: \\\\", allowPath: true);
        if (string.IsNullOrWhiteSpace(input)) return;

        var text = input.Trim();
        var colon = text.IndexOf(':');
        if (colon != 1)
        {
            SetStatus("格式不正确，请按“Z: \\\\服务器\\共享”格式输入");
            return;
        }

        var drive = char.ToUpperInvariant(text[0]);
        if (drive < 'A' || drive > 'Z')
        {
            SetStatus("盘符必须是 A-Z 中的一个字母");
            return;
        }

        var remote = text[(colon + 1)..].Trim().Trim('"').TrimEnd(Path.DirectorySeparatorChar);
        if (!remote.StartsWith(@"\\", StringComparison.Ordinal) || remote.Length <= 2)
        {
            SetStatus(@"网络路径必须以 \\ 开头");
            return;
        }

        var occupied = DriveInfo.GetDrives().Any(d =>
            char.ToUpperInvariant(d.Name[0]) == drive);
        if (occupied)
        {
            SetStatus($"{drive}: 盘符已被占用");
            return;
        }

        try
        {
            await Task.Run(() => FileSystemService.MapNetworkDrive(drive.ToString(), remote));
            RefreshDrives();
            SetStatus($"已将 {remote} 映射为 {drive}:");
        }
        catch (Exception ex)
        {
            SetStatus($"映射失败：{ex.Message}");
        }
    }

    public void RemoveNetworkLocation(SidebarItem item)
    {
        if (!NetworkLocations.Remove(item)) return;

        PersistNetworkLocations();
        SetStatus($"已移除网络位置：{item.Name}");
    }

    private void PersistNetworkLocations()
    {
        _settings.NetworkLocations = NetworkLocations.Select(item => item.Path).ToList();
        SettingsService.Save(_settings);
    }

    private void RefreshDrives()
    {
        Drives.Clear();
        foreach (var item in FileSystemService.GetDrives())
        {
            Drives.Add(item);
        }

        _ = LoadSidebarIconsAsync();
    }

    private static char FindFreeDriveLetter()
    {
        try
        {
            var used = new HashSet<char>(DriveInfo.GetDrives()
                .Select(d => char.ToUpperInvariant(d.Name[0])));

            for (var letter = 'Z'; letter >= 'D'; letter--)
            {
                if (!used.Contains(letter)) return letter;
            }
        }
        catch
        {
            // 枚举驱动器失败时回退到 Z
        }

        return 'Z';
    }

    private async Task RefreshAllTabsAsync()
    {
        foreach (var pane in new[] { LeftPane, RightPane })
        {
            foreach (var tab in pane.Tabs.ToList())
            {
                await tab.RefreshAsync();
            }
        }
    }

    private void ApplyViewSettingsToTabs()
    {
        foreach (var pane in new[] { LeftPane, RightPane })
        {
            foreach (var tab in pane.Tabs)
            {
                tab.ApplyViewSettings();
            }
        }
    }

    private void PersistSettings() => SettingsService.Save(_settings);

    private static string NormalizeTheme(string? theme) => theme switch
    {
        "Light" => "Light",
        "Dark" => "Dark",
        _ => "Default"
    };

    public void RemoveFavorite(SidebarItem item)
    {
        if (!Favorites.Remove(item)) return;
        PersistFavorites();
        SetStatus("已从收藏夹移除");
    }

    private void LoadSidebar()
    {
        QuickAccess.Clear();
        foreach (var item in FileSystemService.GetQuickAccess())
        {
            QuickAccess.Add(item);
        }

        Drives.Clear();
        foreach (var item in FileSystemService.GetDrives())
        {
            Drives.Add(item);
        }

        Favorites.Clear();
        foreach (var path in _settings.Favorites)
        {
            if (!Directory.Exists(path)) continue;

            var item = new SidebarItem(FileSystemService.GetDisplayName(path), path, "\uE735") { IsFavorite = true };
            Favorites.Add(item);
        }

        NetworkLocations.Clear();
        foreach (var path in _settings.NetworkLocations)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;

            var normalized = path.Trim().TrimEnd(Path.DirectorySeparatorChar);
            if (NetworkLocations.Any(item =>
                    string.Equals(item.Path, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            NetworkLocations.Add(new SidebarItem(
                FileSystemService.GetDisplayName(normalized), normalized, "\uE8CE"));
        }
    }

    /// <summary>侧边栏图标逐个加载，避免启动时集中调用 Shell 图标接口。</summary>
    private async Task LoadSidebarIconsAsync()
    {
        var items = QuickAccess.Concat(Drives).Concat(Favorites).ToList();

        foreach (var item in items)
        {
            try
            {
                var icon = ShellIconService.GetExactIcon(item.Path, isDirectory: true);
                if (icon is not null) item.Icon = icon;
            }
            catch
            {
                // 使用字体图标回退
            }

            await Task.Delay(1);
        }
    }

    private static List<string> GetStartupPaths(List<string> paths)
    {
        var valid = paths.Where(Directory.Exists).ToList();
        if (valid.Count == 0) valid.Add(PaneViewModel.DefaultPath);
        return valid;
    }

    private void PersistFavorites()
    {
        _settings.Favorites = Favorites.Select(item => item.Path).ToList();
        SettingsService.Save(_settings);
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PaneViewModel.ActiveTab)) return;
        if (!ReferenceEquals(sender, ActivePane)) return;

        SubscribeActiveTab();
        OnPropertyChanged(nameof(ActiveTab));
        UpdatePreview();
    }

    private void SubscribeActiveTab()
    {
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged -= OnTabPropertyChanged;
        }

        _observedTab = ActiveTab;

        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged += OnTabPropertyChanged;
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DirectoryViewModel.SelectedItem))
        {
            UpdatePreview();
        }
    }

    private void UpdatePreview()
    {
        _ = Preview.UpdateAsync(ActiveTab?.SelectedItem);
    }

    private async void OnAutoRefreshTick(object? sender, EventArgs e)
    {
        if (!_settings.AutoRefresh || _refreshing) return;

        _refreshing = true;

        try
        {
            var panes = IsDualPane ? new[] { LeftPane, RightPane } : new[] { LeftPane };

            foreach (var pane in panes)
            {
                var tab = pane.ActiveTab;
                if (tab is null || tab.IsLoading) continue;
                await tab.AutoRefreshAsync();
            }
        }
        catch
        {
            // 自动刷新失败不应影响界面
        }
        finally
        {
            _refreshing = false;
        }
    }
}
