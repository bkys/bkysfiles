using System.ComponentModel;
using System.Runtime.InteropServices;
using BkysFiles.Models;

namespace BkysFiles.Services;

public static class FileSystemService
{
    /// <summary>“我的电脑”虚拟目录标识。</summary>
    public const string MyComputerPath = "::mycomputer";

    public static bool IsMyComputerPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        var trimmed = path.Trim();
        return string.Equals(trimmed, MyComputerPath, StringComparison.OrdinalIgnoreCase)
               || trimmed is "我的电脑" or "此电脑" or "计算机";
    }

    /// <summary>枚举“我的电脑”下的驱动器。</summary>
    public static List<FileItem> EnumerateMyComputer()
    {
        var items = new List<FileItem>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Network)) continue;

                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? (drive.DriveType == DriveType.Network ? "网络驱动器" : "本地磁盘")
                    : drive.VolumeLabel;
                var displayName = $"{label} ({drive.Name.TrimEnd('\\')})";
                var typeText = drive.DriveType switch
                {
                    DriveType.Network => "网络驱动器",
                    DriveType.Removable => "可移动磁盘",
                    _ => "本地磁盘"
                };

                var total = drive.TotalSize;
                var free = drive.AvailableFreeSpace;
                var usedPercent = total > 0 ? (total - free) * 100.0 / total : 0;
                var detailText = $"{Formats.Size(free)} 可用，共 {Formats.Size(total)}";

                DateTime modified;
                try
                {
                    modified = drive.RootDirectory.LastWriteTime;
                }
                catch
                {
                    modified = DateTime.MinValue;
                }

                items.Add(new FileItem(
                    drive.RootDirectory.FullName, isDirectory: true, total, modified,
                    FileAttributes.Directory, displayName, typeText, Formats.Size(total), detailText,
                    isDrive: true, usedPercent: usedPercent));
            }
            catch
            {
                // 忽略无权限或已断开的驱动器
            }
        }

        return items;
    }

    public static List<FileItem> Enumerate(string path, bool showHidden, CancellationToken cancellationToken = default)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = showHidden ? 0 : FileAttributes.Hidden | FileAttributes.System
        };

        var directory = new DirectoryInfo(path);
        var items = new List<FileItem>(256);

        foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var isDirectory = entry is DirectoryInfo || (entry.Attributes & FileAttributes.Directory) != 0;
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

            items.Add(new FileItem(entry.FullName, isDirectory, size, modified, entry.Attributes));
        }

        return items;
    }

    /// <summary>递归计算文件夹内所有文件的总大小（跳过重解析点与无权限目录）。</summary>
    public static long CalculateDirectorySize(string path)
    {
        long total = 0;
        var pending = new Stack<string>();
        pending.Push(path);

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = 0
        };

        while (pending.Count > 0)
        {
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = new DirectoryInfo(pending.Pop()).EnumerateFileSystemInfos("*", options);
            }
            catch
            {
                continue;
            }

            try
            {
                foreach (var entry in entries)
                {
                    try
                    {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                        if (entry is DirectoryInfo)
                        {
                            pending.Push(entry.FullName);
                        }
                        else if (entry is FileInfo file)
                        {
                            total += file.Length;
                        }
                    }
                    catch
                    {
                        // 忽略单个无权限条目
                    }
                }
            }
            catch
            {
                // 枚举中途不可访问时跳过该目录
            }
        }

        return total;
    }

    public static List<SidebarItem> GetQuickAccess()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new (string Name, string Path, string Glyph)[]
        {
            ("桌面", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE7F4"),
            ("下载", Path.Combine(profile, "Downloads"), "\uE896"),
            ("文档", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5"),
            ("图片", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F"),
            ("音乐", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "\uE8D6"),
            ("视频", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "\uE714")
        };

        var result = new List<SidebarItem>();
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate.Path) || !Directory.Exists(candidate.Path)) continue;
            result.Add(new SidebarItem(candidate.Name, candidate.Path, candidate.Glyph));
        }

        return result;
    }

    public static List<SidebarItem> GetDrives()
    {
        var result = new List<SidebarItem>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady) continue;
                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Network)) continue;

                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? (drive.DriveType == DriveType.Network ? "网络驱动器" : "本地磁盘")
                    : drive.VolumeLabel;

                var item = new SidebarItem($"{label} ({drive.Name.TrimEnd('\\')})", drive.RootDirectory.FullName, "\uE7F1")
                {
                    IsDrive = true
                };

                var total = drive.TotalSize;
                var free = drive.AvailableFreeSpace;
                item.UsedPercent = total > 0 ? (total - free) * 100.0 / total : 0;
                item.DetailText = $"可用 {Formats.Size(free)} / {Formats.Size(total)}";
                result.Add(item);
            }
            catch
            {
                // 忽略无权限或已断开的驱动器
            }
        }

        return result;
    }

    /// <summary>将网络共享映射为本地盘符（持久连接）。</summary>
    public static void MapNetworkDrive(string driveLetter, string remotePath)
    {
        var letter = driveLetter.Trim().TrimEnd(':').ToUpperInvariant();
        if (letter.Length != 1 || letter[0] < 'A' || letter[0] > 'Z')
        {
            throw new ArgumentException("盘符必须是 A-Z 中的一个字母");
        }

        var resource = new NetResource
        {
            Type = 1, // RESOURCETYPE_DISK
            LocalName = letter + ":",
            RemoteName = remotePath
        };

        var result = WNetAddConnection2(ref resource, null, null, 0);
        if (result != 0) throw new Win32Exception(result);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NetResource
    {
        public int Scope;
        public int Type;
        public int DisplayType;
        public int Usage;
        public string? LocalName;
        public string? RemoteName;
        public string? Comment;
        public string? Provider;
    }

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetAddConnection2(
        ref NetResource netResource, string? password, string? username, int flags);

    public static string GetDisplayName(string path)
    {
        if (IsMyComputerPath(path)) return "我的电脑";

        try
        {
            var root = Path.GetPathRoot(path);
            if (!string.IsNullOrEmpty(root))
            {
                var normalized = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(normalized, root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                {
                    var drive = new DriveInfo(root);
                    var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                        ? (drive.DriveType == DriveType.Network ? "网络驱动器" : "本地磁盘")
                        : drive.VolumeLabel;
                    return $"{label} ({drive.Name.TrimEnd('\\')})";
                }
            }
        }
        catch
        {
            // 忽略驱动器信息读取失败
        }

        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    public static string GetDriveInfoText(string path)
    {
        if (IsMyComputerPath(path)) return string.Empty;

        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root)) return string.Empty;

            var drive = new DriveInfo(root);
            if (!drive.IsReady) return string.Empty;

            return $"可用 {Formats.Size(drive.AvailableFreeSpace)}，共 {Formats.Size(drive.TotalSize)}";
        }
        catch
        {
            return string.Empty;
        }
    }

    public static DateTime GetDirectoryStamp(string path)
    {
        try
        {
            return Directory.GetLastWriteTimeUtc(path);
        }
        catch
        {
            return DateTime.MinValue;
        }
    }
}
