using Avalonia.Media.Imaging;
using BkysFiles.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BkysFiles.Models;

public sealed partial class FileItem : ObservableObject
{
    public FileItem(
        string fullPath, bool isDirectory, long size, DateTime modified, FileAttributes attributes,
        string? displayName = null, string? typeText = null, string? sizeText = null,
        string? detailText = null, bool isDrive = false, double usedPercent = 0)
    {
        FullPath = fullPath;
        IsDirectory = isDirectory;
        Size = size;
        Modified = modified;
        Attributes = attributes;
        IsDrive = isDrive;
        UsedPercent = usedPercent;
        IsLowSpace = isDrive && usedPercent >= 90;
        Extension = isDirectory ? string.Empty : Path.GetExtension(fullPath);

        var trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        Name = !string.IsNullOrWhiteSpace(displayName)
            ? displayName
            : string.IsNullOrEmpty(name) ? fullPath : name;

        TypeText = typeText ?? FileTypeInfo.GetTypeName(Extension, isDirectory);
        SizeText = sizeText ?? (isDirectory ? string.Empty : Formats.Size(size));
        DetailText = detailText ?? string.Empty;        ModifiedText = modified.Year < 1601 ? string.Empty : modified.ToString("yyyy/MM/dd HH:mm");
        Glyph = FileTypeInfo.GetGlyph(Extension, isDirectory);
    }

    public string FullPath { get; }

    public string Name { get; }

    public bool IsDirectory { get; }

    public long Size { get; }

    public DateTime Modified { get; }

    public string Extension { get; }

    public FileAttributes Attributes { get; }

    public string TypeText { get; }

    [ObservableProperty]
    private string _sizeText;

    /// <summary>文件夹是否正在计算总大小。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSizeAction))]
    [NotifyPropertyChangedFor(nameof(ShowComputedSize))]
    private bool _isCalculatingSize;

    /// <summary>文件夹是否已计算出总大小。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSizeAction))]
    [NotifyPropertyChangedFor(nameof(ShowComputedSize))]
    private bool _hasComputedSize;

    /// <summary>大小列显示“计算大小”按钮（文件夹且尚未计算）。</summary>
    public bool ShowSizeAction => IsDirectory && !HasComputedSize && !IsCalculatingSize;

    /// <summary>大小列显示具体大小文本。</summary>
    public bool ShowComputedSize => !IsCalculatingSize && (!IsDirectory || HasComputedSize);

    /// <summary>是否正在文件列表内联编辑名称。</summary>
    [ObservableProperty]
    private bool _isRenaming;

    /// <summary>内联编辑中的名称文本。</summary>
    [ObservableProperty]
    private string _renameText = string.Empty;

    /// <summary>附加说明（如磁盘可用/总容量）。</summary>
    public string DetailText { get; }

    public bool IsDrive { get; }

    public double UsedPercent { get; }

    /// <summary>磁盘可用空间不足（已用超过 90%）时容量条显示为红色。</summary>
    public bool IsLowSpace { get; }

    public string ModifiedText { get; }

    public string Glyph { get; }

    /// <summary>写入文件夹递归计算后的总大小。</summary>
    public void SetComputedSize(long size)
    {
        SizeText = Formats.Size(size);
        HasComputedSize = true;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIcon))]
    private Bitmap? _icon;

    public bool HasIcon => Icon is not null;

    public bool IsHidden => (Attributes & FileAttributes.Hidden) != 0;
}
