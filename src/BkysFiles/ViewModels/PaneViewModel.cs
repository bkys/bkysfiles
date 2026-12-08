using System.Collections.ObjectModel;
using BkysFiles.Models;
using BkysFiles.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BkysFiles.ViewModels;

public sealed partial class PaneViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly Action<string> _reportStatus;

    public PaneViewModel(string side, AppSettings settings, Action<string> reportStatus)
    {
        Side = side;
        _settings = settings;
        _reportStatus = reportStatus;
    }

    public string Side { get; }

    public static string DefaultPath => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public ObservableCollection<DirectoryViewModel> Tabs { get; } = new();

    /// <summary>转发当前栏标签的内联重命名请求。</summary>
    public event Action<FileItem>? RenameRequested;

    private DirectoryViewModel? _activeTab;

    public DirectoryViewModel? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (!SetProperty(ref _activeTab, value)) return;

            // 首次激活的标签才开始加载内容
            if (value is not null)
            {
                _ = value.EnsureLoadedAsync();
            }
        }
    }

    [ObservableProperty]
    private bool _isActive;

    public async Task InitializeAsync(IReadOnlyList<string> paths, int activeIndex)
    {
        var valid = paths
            .Where(path => Directory.Exists(path) || FileSystemService.IsMyComputerPath(path))
            .ToList();
        if (valid.Count == 0) valid.Add(DefaultPath);

        foreach (var path in valid)
        {
            Tabs.Add(CreateTab(path));
        }

        var index = Math.Clamp(activeIndex, 0, Tabs.Count - 1);
        ActiveTab = Tabs[index];

        // 只等待当前标签加载完成，其余标签在首次切换到时加载
        await Tabs[index].EnsureLoadedAsync();
    }

    public async Task<DirectoryViewModel> AddTabAsync(string path, bool activate = true)
    {
        var tab = CreateTab(path);
        Tabs.Add(tab);

        if (activate) ActiveTab = tab;

        await tab.NavigateAsync(path, addHistory: false);
        return tab;
    }

    public Task NewTabAsync() => AddTabAsync(FileSystemService.MyComputerPath);

    private DirectoryViewModel CreateTab(string path)
    {
        var tab = new DirectoryViewModel(path, _settings, _reportStatus);
        tab.RenameRequested += item => RenameRequested?.Invoke(item);
        return tab;
    }

    public void CloseTab(DirectoryViewModel? tab)
    {
        if (tab is null) return;

        if (Tabs.Count <= 1)
        {
            _reportStatus("至少需要保留一个标签页");
            return;
        }

        var index = Tabs.IndexOf(tab);
        var wasActive = ReferenceEquals(ActiveTab, tab);
        if (index < 0) return;

        Tabs.Remove(tab);

        // 关闭当前标签后激活相邻标签（优先右侧，其次左侧）
        if (wasActive || ActiveTab is null)
        {
            ActiveTab = Tabs[Math.Clamp(index, 0, Tabs.Count - 1)];
        }

        tab.Dispose();
    }

    public void NextTab()
    {
        if (Tabs.Count < 2 || ActiveTab is null) return;
        var index = (Tabs.IndexOf(ActiveTab) + 1) % Tabs.Count;
        ActiveTab = Tabs[index];
    }

    public void PreviousTab()
    {
        if (Tabs.Count < 2 || ActiveTab is null) return;
        var index = (Tabs.IndexOf(ActiveTab) - 1 + Tabs.Count) % Tabs.Count;
        ActiveTab = Tabs[index];
    }

    public void Activate()
    {
        if (!IsActive) IsActive = true;
    }
}
