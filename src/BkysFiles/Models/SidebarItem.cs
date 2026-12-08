using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BkysFiles.Models;

public sealed partial class SidebarItem : ObservableObject
{
    public SidebarItem(string name, string path, string glyph)
    {
        Name = name;
        Path = path;
        Glyph = glyph;
    }

    public string Name { get; }

    public string Path { get; }

    public string Glyph { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIcon))]
    private Bitmap? _icon;

    public bool HasIcon => Icon is not null;

    public bool IsDrive { get; init; }

    public bool IsFavorite { get; init; }

    [ObservableProperty]
    private string? _detailText;

    [ObservableProperty]
    private double _usedPercent;

    public bool ShowCapacity => IsDrive;
}
