namespace BkysFiles.Services;

public static class FileClipboard
{
    public static IReadOnlyList<string> Paths { get; private set; } = Array.Empty<string>();

    public static bool IsCut { get; private set; }

    public static bool HasFiles => Paths.Count > 0;

    public static void Set(IEnumerable<string> paths, bool cut)
    {
        Paths = paths.ToList();
        IsCut = cut;
    }

    public static void Clear()
    {
        Paths = Array.Empty<string>();
        IsCut = false;
    }
}
