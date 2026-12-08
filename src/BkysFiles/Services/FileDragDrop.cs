using Avalonia.Input;

namespace BkysFiles.Services;

/// <summary>应用内文件拖拽的数据格式。</summary>
public static class FileDragDrop
{
    public const string Format = "bkysfiles/files";

    public static DataObject Create(IReadOnlyList<string> paths)
    {
        var data = new DataObject();
        data.Set(Format, paths.ToArray());
        data.Set(DataFormats.Text, string.Join(Environment.NewLine, paths));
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

        return null;
    }
}
