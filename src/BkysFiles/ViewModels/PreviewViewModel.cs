using Avalonia.Media.Imaging;
using BkysFiles.Models;
using BkysFiles.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BkysFiles.ViewModels;

public sealed partial class PreviewViewModel : ObservableObject
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".ico"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".json", ".xml", ".yml", ".yaml", ".csv", ".cs", ".js", ".ts",
        ".html", ".css", ".py", ".rs", ".java", ".go", ".sql", ".ps1", ".bat", ".cmd", ".ini",
        ".cfg", ".toml", ".gitignore", ".editorconfig"
    };

    private CancellationTokenSource? _cts;

    [ObservableProperty]
    private bool _hasItem;

    [ObservableProperty]
    private string _name = "未选择项目";

    [ObservableProperty]
    private string _infoText = "选择一个文件以查看预览";

    [ObservableProperty]
    private string _path = string.Empty;

    [ObservableProperty]
    private string _glyph = "\uE7C3";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIcon))]
    [NotifyPropertyChangedFor(nameof(ShowIcon))]
    [NotifyPropertyChangedFor(nameof(ShowGlyph))]
    private Bitmap? _icon;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    [NotifyPropertyChangedFor(nameof(ShowIcon))]
    [NotifyPropertyChangedFor(nameof(ShowGlyph))]
    private Bitmap? _image;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText))]
    [NotifyPropertyChangedFor(nameof(ShowIcon))]
    [NotifyPropertyChangedFor(nameof(ShowGlyph))]
    private string? _text;

    public bool HasIcon => Icon is not null;

    public bool HasImage => Image is not null;

    public bool HasText => !string.IsNullOrEmpty(Text);

    public bool ShowIcon => HasIcon && !HasImage && !HasText;

    public bool ShowGlyph => !HasIcon && !HasImage && !HasText;

    public async Task UpdateAsync(FileItem? item)
    {
        _cts?.Cancel();
        var cts = new CancellationTokenSource();
        _cts = cts;

        Image = null;
        Text = null;
        Icon = null;
        IsLoading = false;

        if (item is null)
        {
            HasItem = false;
            Name = "未选择项目";
            InfoText = "选择一个文件以查看预览";
            Path = string.Empty;
            Glyph = "\uE7C3";
            return;
        }

        HasItem = true;
        Name = item.Name;
        Path = item.FullPath;
        Glyph = item.Glyph;
        InfoText = item.IsDirectory
            ? $"文件夹 · {item.ModifiedText}"
            : $"{item.TypeText} · {item.SizeText} · {item.ModifiedText}";

        try
        {
            Icon = ShellIconService.GetIcon(item.FullPath, item.IsDirectory, size: 256);
        }
        catch
        {
            Icon = null;
        }

        if (item.IsDirectory) return;

        var extension = item.Extension;

        if (ImageExtensions.Contains(extension) && item.Size is > 0 and < 40 * 1024 * 1024)
        {
            IsLoading = true;
            try
            {
                var bitmap = await Task.Run(() => DecodeImage(item.FullPath), cts.Token);
                if (!cts.IsCancellationRequested && bitmap is not null)
                {
                    Image = bitmap;
                }
            }
            catch
            {
                // 图片解码失败时保持纯信息预览
            }
            finally
            {
                if (ReferenceEquals(_cts, cts)) IsLoading = false;
            }

            return;
        }

        if (TextExtensions.Contains(extension) && item.Size < 1024 * 1024)
        {
            try
            {
                var content = await Task.Run(() => ReadText(item.FullPath), cts.Token);
                if (!cts.IsCancellationRequested) Text = content;
            }
            catch
            {
                // 忽略无法读取的文本文件
            }
        }
    }

    private static Bitmap? DecodeImage(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, 720);
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadText(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var probe = new byte[Math.Min(512, (int)Math.Min(stream.Length, 512))];
            var read = stream.Read(probe, 0, probe.Length);
            for (var i = 0; i < read; i++)
            {
                if (probe[i] == 0) return null;
            }

            stream.Position = 0;
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            var buffer = new char[20000];
            var count = reader.ReadBlock(buffer, 0, buffer.Length);
            return count == 0 ? null : new string(buffer, 0, count);
        }
        catch
        {
            return null;
        }
    }
}
