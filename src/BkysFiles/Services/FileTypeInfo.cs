namespace BkysFiles.Services;

public static class FileTypeInfo
{
    private static readonly Dictionary<string, string> TypeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        [".txt"] = "文本文档",
        [".md"] = "Markdown 文档",
        [".log"] = "日志文件",
        [".json"] = "JSON 文件",
        [".xml"] = "XML 文件",
        [".yml"] = "YAML 文件",
        [".yaml"] = "YAML 文件",
        [".csv"] = "CSV 文件",
        [".pdf"] = "PDF 文档",
        [".doc"] = "Word 文档",
        [".docx"] = "Word 文档",
        [".xls"] = "Excel 表格",
        [".xlsx"] = "Excel 表格",
        [".ppt"] = "PowerPoint 演示文稿",
        [".pptx"] = "PowerPoint 演示文稿",
        [".jpg"] = "图片",
        [".jpeg"] = "图片",
        [".png"] = "图片",
        [".gif"] = "图片",
        [".bmp"] = "图片",
        [".webp"] = "图片",
        [".svg"] = "矢量图片",
        [".ico"] = "图标文件",
        [".mp4"] = "视频",
        [".mkv"] = "视频",
        [".avi"] = "视频",
        [".mov"] = "视频",
        [".wmv"] = "视频",
        [".mp3"] = "音频",
        [".flac"] = "音频",
        [".wav"] = "音频",
        [".m4a"] = "音频",
        [".zip"] = "压缩文件",
        [".rar"] = "压缩文件",
        [".7z"] = "压缩文件",
        [".tar"] = "压缩文件",
        [".gz"] = "压缩文件",
        [".exe"] = "应用程序",
        [".msi"] = "安装程序",
        [".dll"] = "应用程序扩展",
        [".sys"] = "系统文件",
        [".lnk"] = "快捷方式",
        [".ini"] = "配置文件",
        [".cfg"] = "配置文件",
        [".cs"] = "C# 源代码",
        [".js"] = "JavaScript 文件",
        [".ts"] = "TypeScript 文件",
        [".html"] = "HTML 文档",
        [".css"] = "样式表",
        [".py"] = "Python 源代码",
        [".rs"] = "Rust 源代码",
        [".java"] = "Java 源代码",
        [".go"] = "Go 源代码",
        [".sql"] = "SQL 文件",
        [".ps1"] = "PowerShell 脚本",
        [".bat"] = "批处理文件",
        [".cmd"] = "批处理文件",
        [".ttf"] = "字体文件",
        [".otf"] = "字体文件",
        [".iso"] = "光盘映像",
        [".torrent"] = "种子文件"
    };

    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "\uEB9F",
        [".jpeg"] = "\uEB9F",
        [".png"] = "\uEB9F",
        [".gif"] = "\uEB9F",
        [".bmp"] = "\uEB9F",
        [".webp"] = "\uEB9F",
        [".svg"] = "\uEB9F",
        [".ico"] = "\uEB9F",
        [".mp3"] = "\uE8D6",
        [".flac"] = "\uE8D6",
        [".wav"] = "\uE8D6",
        [".m4a"] = "\uE8D6",
        [".mp4"] = "\uE714",
        [".mkv"] = "\uE714",
        [".avi"] = "\uE714",
        [".mov"] = "\uE714",
        [".zip"] = "\uE7B8",
        [".rar"] = "\uE7B8",
        [".7z"] = "\uE7B8",
        [".tar"] = "\uE7B8",
        [".gz"] = "\uE7B8",
        [".pdf"] = "\uE8A5",
        [".doc"] = "\uE8A5",
        [".docx"] = "\uE8A5",
        [".xls"] = "\uE8A5",
        [".xlsx"] = "\uE8A5",
        [".ppt"] = "\uE8A5",
        [".pptx"] = "\uE8A5",
        [".exe"] = "\uE7C3",
        [".msi"] = "\uE7C3",
        [".lnk"] = "\uE71B"
    };

    public static string GetTypeName(string extension, bool isDirectory)
    {
        if (isDirectory) return "文件夹";
        if (string.IsNullOrEmpty(extension)) return "文件";
        return TypeNames.TryGetValue(extension, out var name)
            ? name
            : $"{extension.TrimStart('.').ToUpperInvariant()} 文件";
    }

    public static string GetGlyph(string extension, bool isDirectory)
    {
        if (isDirectory) return "\uE8B7";
        if (!string.IsNullOrEmpty(extension) && Glyphs.TryGetValue(extension, out var glyph)) return glyph;
        return "\uE7C3";
    }
}
