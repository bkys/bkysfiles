namespace BkysFiles.Services;

using System.Reflection;
using System.Runtime.InteropServices;

public static class FileOperations
{
    public static async Task<string> PasteAsync(
        IReadOnlyList<string> sources,
        bool cut,
        string targetDirectory,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var copied = 0;

        await Task.Run(() =>
        {
            foreach (var source in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!File.Exists(source) && !Directory.Exists(source)) continue;

                var isDirectory = Directory.Exists(source);
                var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));
                var destination = GetUniquePath(Path.Combine(targetDirectory, name), isDirectory);

                if (string.Equals(
                        Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar),
                        Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (cut)
                {
                    MoveItem(source, destination, isDirectory, cancellationToken);
                }
                else
                {
                    if (isDirectory) CopyDirectory(source, destination, cancellationToken);
                    else File.Copy(source, destination, false);
                }

                copied++;
                progress?.Invoke($"正在{(cut ? "移动" : "复制")} {copied}/{sources.Count} 个项目…");
            }
        }, cancellationToken);

        return cut
            ? $"已移动 {copied} 个项目"
            : $"已复制 {copied} 个项目";
    }

    public static void DeletePermanently(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 单个项目删除失败不阻断其余项目
            }
        }
    }

    private static void MoveItem(string source, string destination, bool isDirectory, CancellationToken cancellationToken)
    {
        try
        {
            if (isDirectory) Directory.Move(source, destination);
            else File.Move(source, destination);
        }
        catch (IOException)
        {
            if (isDirectory) CopyDirectory(source, destination, cancellationToken);
            else File.Copy(source, destination, false);

            if (isDirectory) Directory.Delete(source, true);
            else File.Delete(source);
        }
        catch (UnauthorizedAccessException)
        {
            throw;
        }
    }

    private static void CopyDirectory(string source, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), false);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)), cancellationToken);
        }
    }

    /// <summary>创建空文件；.zip 会生成合法的空压缩包。</summary>
    public static void CreateFile(string path, string extension)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);

        if (string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = new System.IO.Compression.ZipArchive(
                stream, System.IO.Compression.ZipArchiveMode.Create);
        }
    }

    /// <summary>通过 WScript.Shell 创建指向目标路径的 .lnk 快捷方式。</summary>
    public static void CreateShortcut(string shortcutPath, string targetPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("系统未提供 WScript.Shell 组件");

        var shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("无法创建 WScript.Shell 实例");

        try
        {
            var shortcut = shellType.InvokeMember(
                "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath })
                ?? throw new InvalidOperationException("无法创建快捷方式对象");

            var shortcutType = shortcut.GetType();
            shortcutType.InvokeMember(
                "TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });

            var workingDirectory = Directory.Exists(targetPath) ? targetPath : Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(workingDirectory))
            {
                shortcutType.InvokeMember(
                    "WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
            }

            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally
        {
            if (Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
        }
    }

    public static string GetUniquePath(string path, bool isDirectory)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;

        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var baseName = isDirectory ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        var extension = isDirectory ? string.Empty : Path.GetExtension(path);

        for (var index = 1; ; index++)
        {
            var suffix = index == 1 ? " - 副本" : $" - 副本 ({index})";
            var candidate = Path.Combine(directory, baseName + suffix + extension);
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }
}
