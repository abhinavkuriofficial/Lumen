using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lumen.Core.Desktop;

/// <summary>
/// Gets an app's real, high-resolution icon from Windows (the same icon Explorer shows),
/// including Store apps and shortcuts.
///
/// Quality: apps ship their icons at fixed sizes (16, 32, 48, 256 px). Asking Windows for an
/// in-between size like 90 px makes it stretch the small 48 px icon, which looks blurry.
/// So we always ask for one of the real sizes at or above what we need (256 for anything
/// over 48) and let WPF shrink it with high-quality scaling. Costs about 0.25 MB per app.
/// </summary>
public static class AppIcons
{
    public static BitmapSource? Load(string path, int pixelSize)
    {
        IShellItemImageFactory? factory = null;
        IntPtr hbitmap = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);

            int request = pixelSize <= 32 ? 32 : pixelSize <= 48 ? 48 : 256;
            var size = new NativeSize { Width = request, Height = request };
            if (factory.GetImage(size, SIIGBF_ICONONLY | SIIGBF_BIGGERSIZEOK, out hbitmap) != 0 || hbitmap == IntPtr.Zero)
                return null;

            return ToBitmapSource(hbitmap);
        }
        catch (Exception)
        {
            return null; // missing file or odd item: the dock shows a blank tile instead of crashing
        }
        finally
        {
            if (hbitmap != IntPtr.Zero) DeleteObject(hbitmap);
            if (factory is not null) Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>The name Windows shows for an item, e.g. "Microsoft Store" for shell:AppsFolder\...</summary>
    public static string? DisplayName(string path)
    {
        object? item = null;
        try
        {
            var iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); // IShellItem
            SHCreateItemFromParsingNameObj(path, IntPtr.Zero, ref iid, out item);
            if (item is not IShellItemName named || named.GetDisplayName(0 /* SIGDN_NORMALDISPLAY */, out var p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); }
            finally { Marshal.FreeCoTaskMem(p); }
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (item is not null) Marshal.ReleaseComObject(item);
        }
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemName
    {
        void BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IntPtr parent);
        [PreserveSig] int GetDisplayName(int sigdn, out IntPtr name);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false, EntryPoint = "SHCreateItemFromParsingName")]
    private static extern void SHCreateItemFromParsingNameObj(string path, IntPtr bindCtx, ref Guid riid,
        [MarshalAs(UnmanagedType.IUnknown)] out object item);

    /// <summary>
    /// Copies the pixels out of a Windows bitmap. (WPF's built-in converter
    /// drops transparency, which would give icons black corners.)
    /// </summary>
    private static BitmapSource ToBitmapSource(IntPtr hbitmap)
    {
        GetObject(hbitmap, Marshal.SizeOf<BitmapInfoNative>(), out BitmapInfoNative info);
        int width = info.Width, height = Math.Abs(info.Height);

        var header = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height, // negative = rows top to bottom
            Planes = 1,
            BitCount = 32,
        };
        var pixels = new byte[width * height * 4];
        var screenDc = GetDC(IntPtr.Zero);
        try { GetDIBits(screenDc, hbitmap, 0, (uint)height, pixels, ref header, 0); }
        finally { ReleaseDC(IntPtr.Zero, screenDc); }

        // Some old icons have no alpha at all: make them fully opaque.
        bool anyAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        bitmap.Freeze(); // frozen = shareable and cheaper for WPF
        return bitmap;
    }

    // ---------------- Win32 / Shell ----------------

    private const int SIIGBF_BIGGERSIZEOK = 0x1; // return a larger real icon instead of stretching a small one
    private const int SIIGBF_ICONONLY = 0x4;

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoNative
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindCtx, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr obj, int size, out BitmapInfoNative info);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbitmap, uint start, uint lines, byte[] bits, ref BitmapInfoHeader info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
}
