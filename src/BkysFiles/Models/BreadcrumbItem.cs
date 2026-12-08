namespace BkysFiles.Models;

public sealed class BreadcrumbItem
{
    public BreadcrumbItem(string name, string path, bool showSeparator, bool isLast)
    {
        Name = name;
        Path = path;
        ShowSeparator = showSeparator;
        IsLast = isLast;
    }

    public string Name { get; }

    public string Path { get; }

    public bool ShowSeparator { get; }

    public bool IsLast { get; }
}
