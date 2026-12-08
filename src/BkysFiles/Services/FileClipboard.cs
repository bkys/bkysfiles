namespace BkysFiles.Services;

public static class FileClipboard
{
    public static IReadOnlyList<string> Paths { get; private set; } = Array.Empty<string>();

    public static bool IsCut { get; private set; }

    public static bool HasFiles => Paths.Count > 0;

    /// <summary>剪贴板内容变化（用于刷新粘贴按钮可用状态）。</summary>
    public static event Action? Changed;

    public static void Set(IEnumerable<string> paths, bool cut)
    {
        Paths = paths.ToList();
        IsCut = cut;
        Changed?.Invoke();
    }

    public static void Clear()
    {
        Paths = Array.Empty<string>();
        IsCut = false;
        Changed?.Invoke();
    }
}
