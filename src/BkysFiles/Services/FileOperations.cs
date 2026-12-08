namespace BkysFiles.Services;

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
