using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace BkysFiles.Services;

/// <summary>应用内文件拖拽的数据格式，同时提供系统文件拖放格式。</summary>
public static class FileDragDrop
{
    public const string Format = "bkysfiles/files";

    public static DataObject Create(IReadOnlyList<string> paths, IReadOnlyList<IStorageItem>? storageItems = null)
    {
        var data = new DataObject();
        data.Set(Format, paths.ToArray());
        data.Set(DataFormats.Text, string.Join(Environment.NewLine, paths));

        // 提供标准 CF_HDROP 数据，才能拖到资源管理器、桌面、任务栏等系统位置
        if (storageItems is { Count: > 0 })
        {
            data.Set(DataFormats.Files, storageItems.ToArray());
        }

        return data;
    }

    public static string[]? GetPaths(IDataObject? data)
    {
        if (data is null) return null;

        try
        {
            if (data.Get(Format) is string[] paths && paths.Length > 0) return paths;
        }
        catch
        {
            // 忽略不支持的数据格式
        }

        try
        {
            var items = data.GetFiles();
            if (items is not null)
            {
                var paths = items
                    .Select(item => item.TryGetLocalPath())
                    .Where(path => !string.IsNullOrEmpty(path))
                    .Cast<string>()
                    .ToArray();
                if (paths.Length > 0) return paths;
            }
        }
        catch
        {
            // 忽略不支持的数据格式
        }

        return null;
    }
}
