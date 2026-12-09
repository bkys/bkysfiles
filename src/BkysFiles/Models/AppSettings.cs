namespace BkysFiles.Models;

public sealed class AppSettings
{
    public string Theme { get; set; } = "Default";

    public bool ShowHidden { get; set; }

    public bool DualPane { get; set; } = true;

    public bool PreviewVisible { get; set; } = true;

    public bool AutoRefresh { get; set; } = true;

    /// <summary>默认视图：Details / Medium / Large。</summary>
    public string ViewMode { get; set; } = "Details";

    /// <summary>按文件夹记忆的视图模式：规范化路径 → Details / Medium / Large。</summary>
    public Dictionary<string, string> FolderViewModes { get; set; } = new();

    /// <summary>图标视图下显示文件大小。</summary>
    public bool ShowIconSize { get; set; }

    /// <summary>图标视图下显示修改日期。</summary>
    public bool ShowIconDate { get; set; }

    /// <summary>双击空白处返回上一级。</summary>
    public bool DoubleClickBlankUp { get; set; } = true;

    /// <summary>打开文件/文件夹方式：Double 双击 / Single 单击。</summary>
    public string OpenMode { get; set; } = "Double";

    /// <summary>快捷键映射：动作 Id → 手势字符串（如 Ctrl+T）。</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new();

    public double WindowWidth { get; set; } = 1280;

    public double WindowHeight { get; set; } = 760;

    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    public bool WindowMaximized { get; set; }

    public List<string> Favorites { get; set; } = new();

    /// <summary>手动添加的网络位置（UNC 路径）。</summary>
    public List<string> NetworkLocations { get; set; } = new();

    public List<string> LeftTabs { get; set; } = new();

    public List<string> RightTabs { get; set; } = new();

    public int LeftActiveTab { get; set; }

    public int RightActiveTab { get; set; }

    public int ActivePane { get; set; }

    /// <summary>启动时自动检查 GitHub 发布页更新。</summary>
    public bool AutoCheckUpdate { get; set; } = true;

    /// <summary>用户选择“不更新此版本”时记录的版本号。</summary>
    public string SkippedUpdateVersion { get; set; } = string.Empty;

    /// <summary>用户选择“7 天后再提醒”后的下一次提醒时间。</summary>
    public DateTime? UpdateRemindAfter { get; set; }

    /// <summary>侧边栏分区顺序，逗号分隔：QuickAccess,Favorites,Network,Drives。</summary>
    public string SidebarSectionOrder { get; set; } = string.Empty;

    /// <summary>隐藏的侧边栏分区，逗号分隔。</summary>
    public string HiddenSidebarSections { get; set; } = string.Empty;

    /// <summary>收起的侧边栏分区，逗号分隔。</summary>
    public string CollapsedSidebarSections { get; set; } = string.Empty;
}
