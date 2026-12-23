using System.Runtime.InteropServices;

namespace Lekuk.Windows;

/// <summary>Piksel BGRA premultiplied, baris atas lebih dulu.</summary>
public sealed record IconPixels(int Width, int Height, byte[] Data);

public static class ShellIcons
{
    /// <summary>Ikon atau gambar mini seperti di Explorer. Panggil dari thread STA.</summary>
    public static IconPixels? Read(string path, int size, bool iconOnly = false)
    {
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, 0, in id, out var factory) != 0 || factory is null) return null;
        nint bitmap = 0;
        try
        {
            const int BiggerOk = 1, IconOnly = 4;
            if (factory.GetImage(new SIZE { cx = size, cy = size }, BiggerOk | (iconOnly ? IconOnly : 0), out bitmap) != 0 || bitmap == 0) return null;
            return Pixels(bitmap);
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>Nama jenis berkas seperti di Explorer, dalam bahasa Windows.</summary>
    public static string TypeName(string path)
    {
        var info = new SHFILEINFO { Name = "", Type = "" };
        return SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<SHFILEINFO>(), 0x400) != 0 ? info.Type : "";
    }

    internal static IconPixels? Pixels(nint bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out var info) == 0) return null;
        var header = new BITMAPINFOHEADER { biSize = 40, biWidth = info.bmWidth, biHeight = -info.bmHeight, biPlanes = 1, biBitCount = 32 };
        var data = new byte[info.bmWidth * info.bmHeight * 4];
        nint dc = GetDC(0);
        try { if (GetDIBits(dc, bitmap, 0, (uint)info.bmHeight, data, ref header, 0) == 0) return null; }
        finally { ReleaseDC(0, dc); }

        // Gambar tanpa saluran alfa datang dengan alfa nol di semua piksel.
        bool opaque = true;
        for (int i = 3; i < data.Length; i += 4) if (data[i] != 0) { opaque = false; break; }
        if (opaque) { for (int i = 3; i < data.Length; i += 4) data[i] = 255; }
        else Core.Desk.Alpha.Premultiply(data);
        return new(info.bmWidth, info.bmHeight, data);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out nint bitmap); }

    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public nint bmBits; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO { public nint Icon; public int Index; public uint Attributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern nint SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, int size, uint flags);
    [DllImport("gdi32.dll")] private static extern int GetObject(nint handle, int size, out BITMAP info);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] data, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
}
