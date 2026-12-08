using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BkysFiles.Services;

/// <summary>
/// 通过 Windows Shell API 获取系统原生文件图标，并转换为 Avalonia 位图。
/// 图标按「扩展名 + 尺寸」缓存，避免大量重复的 Shell 调用。
/// </summary>
public static class ShellIconService
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_SMALLICON = 0x000000001;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;

    private const int SHIL_EXTRALARGE = 2;
    private const int SHIL_JUMBO = 4;
    private const uint ILD_TRANSPARENT = 0x1;

    private const int BI_RGB = 0;

    private static readonly Guid IID_IImageList = new("46EB5926-582E-4017-9FDF-E8998DAA0950");

    private static readonly Dictionary<string, Bitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Bitmap? GetIcon(string path, bool isDirectory, int size = 16)
    {
        var bucket = NormalizeSize(size);
        var key = (isDirectory ? "dir" : Path.GetExtension(path).ToLowerInvariant()) + "|" + bucket;
        if (Cache.TryGetValue(key, out var cached)) return cached;

        Bitmap? bitmap = null;
        try
        {
            bitmap = Load(path, isDirectory, bucket);
        }
        catch
        {
            // 忽略单个图标的异常，界面回退到字体图标
        }

        Cache[key] = bitmap;
        return bitmap;
    }


    public static Bitmap? GetExactIcon(string path, bool isDirectory, int size = 16)
    {
        var bucket = NormalizeSize(size);
        var key = "exact:" + path + "|" + bucket;
        if (Cache.TryGetValue(key, out var cached)) return cached;

        Bitmap? bitmap = null;
        try
        {
            bitmap = Load(path, isDirectory, bucket);
        }
        catch
        {
        }

        Cache[key] = bitmap;
        return bitmap;
    }

    private static int NormalizeSize(int size) => size switch
    {
        <= 16 => 16,
        <= 32 => 32,
        <= 64 => 64,
        _ => 256
    };

    private static Bitmap? Load(string path, bool isDirectory, int size)
    {
        if (size <= 32) return LoadDirect(path, isDirectory, size > 16);

        return LoadFromImageList(path, isDirectory, size);
    }

    private static Bitmap? LoadDirect(string path, bool isDirectory, bool large)
    {
        var info = new SHFILEINFO();
        var attribute = isDirectory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;
        var flags = SHGFI_ICON | (large ? SHGFI_LARGEICON : SHGFI_SMALLICON);
        var size = (uint)Marshal.SizeOf<SHFILEINFO>();

        var result = SHGetFileInfo(path, attribute, ref info, size, flags);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
        {
            result = SHGetFileInfo(path, attribute, ref info, size, flags | SHGFI_USEFILEATTRIBUTES);
        }

        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;

        try
        {
            return ConvertIcon(info.hIcon);
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    private static Bitmap? LoadFromImageList(string path, bool isDirectory, int size)
    {
        var info = new SHFILEINFO();
        var attribute = isDirectory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;
        var fileInfoSize = (uint)Marshal.SizeOf<SHFILEINFO>();

        // 先取系统图像列表索引；SHGFI_SYSICONINDEX 在部分系统上返回 0，
        // 因此从 ICON 结果中的 iIcon 获取索引。
        var iconResult = SHGetFileInfo(
            path, attribute, ref info, fileInfoSize, SHGFI_ICON | SHGFI_LARGEICON);
        if (iconResult == IntPtr.Zero) return null;
        if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon);

        var listIndex = size >= 256 ? SHIL_JUMBO : SHIL_EXTRALARGE;
        var bitmap = GetFromImageList(info.iIcon, listIndex);

        if (bitmap is null && listIndex == SHIL_JUMBO)
        {
            bitmap = GetFromImageList(info.iIcon, SHIL_EXTRALARGE);
        }

        return bitmap ?? LoadDirect(path, isDirectory, large: true);
    }

    private static Bitmap? GetFromImageList(int iconIndex, int listIndex)
    {
        var iid = IID_IImageList;
        if (SHGetImageList(listIndex, ref iid, out var imageList) != 0 || imageList is null) return null;

        try
        {
            if (imageList.GetIcon(iconIndex, ILD_TRANSPARENT, out var hIcon) != 0 || hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return ConvertIcon(hIcon);
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(imageList);
        }
    }

    private static Bitmap? ConvertIcon(IntPtr hIcon)
    {
        if (!GetIconInfo(hIcon, out var iconInfo)) return null;

        try
        {
            if (iconInfo.hbmColor == IntPtr.Zero) return null;
            if (GetObject(iconInfo.hbmColor, Marshal.SizeOf<BITMAP>(), out var bitmap) == 0) return null;

            var width = bitmap.bmWidth;
            var height = bitmap.bmHeight;
            if (width <= 0 || height <= 0 || width > 512 || height > 512) return null;

            var header = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BI_RGB
                }
            };

            var pixels = new byte[width * height * 4];
            var hdc = GetDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero) return null;

            try
            {
                var scanLines = GetDIBits(hdc, iconInfo.hbmColor, 0, (uint)height, pixels, ref header, 0);
                if (scanLines == 0) return null;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, hdc);
            }

            var hasAlpha = false;
            for (var i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] == 0) continue;
                hasAlpha = true;
                break;
            }

            if (!hasAlpha)
            {
                for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            }

            var target = new WriteableBitmap(
                new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);

            using (var framebuffer = target.Lock())
            {
                var rowBytes = width * 4;
                for (var y = 0; y < height; y++)
                {
                    Marshal.Copy(pixels, y * rowBytes, IntPtr.Add(framebuffer.Address, y * framebuffer.RowBytes), rowBytes);
                }
            }

            return target;
        }
        finally
        {
            if (iconInfo.hbmColor != IntPtr.Zero) DeleteObject(iconInfo.hbmColor);
            if (iconInfo.hbmMask != IntPtr.Zero) DeleteObject(iconInfo.hbmMask);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public short bmPlanes;
        public short bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public short biPlanes;
        public short biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
    }

    [ComImport]
    [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        int Add(IntPtr hbmImage, IntPtr hbmMask, out int pi);

        int ReplaceIcon(int i, IntPtr hicon, out int pi);

        int SetOverlayImage(int iImage, int iOverlay);

        int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);

        int AddMasked(IntPtr hbmImage, uint crMask, out int pi);

        int Draw(IntPtr pimldp);

        int Remove(int i);

        int GetIcon(int i, uint flags, out IntPtr picon);
    }

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("shell32.dll")]
    private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList? ppv);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObject(IntPtr hgdiobj, int cbBuffer, out BITMAP lpvObject);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(
        IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, byte[] lpvBits,
        ref BITMAPINFO lpbi, uint uUsage);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}
