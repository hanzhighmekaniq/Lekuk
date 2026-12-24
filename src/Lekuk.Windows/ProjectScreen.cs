using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public enum ProjectMode { ThisOnly = 1, Duplicate = 2, Extend = 4, SecondOnly = 8 }

/// <summary>Pilihan tampilan yang sama dengan Win+P.</summary>
public static class ProjectScreen
{
    /// <returns>Salah bila tidak ada layar kedua untuk pilihan itu.</returns>
    public static bool Set(ProjectMode mode) => SetDisplayConfig(0, 0, 0, 0, (uint)mode | 0x80) == 0;

    /// <summary>Pilihan yang sedang berlaku; null bila tidak terbaca.</summary>
    public static ProjectMode? Read()
    {
        const uint current = 4;
        if (GetDisplayConfigBufferSizes(current, out uint paths, out uint modes) != 0) return null;
        nint a = Marshal.AllocHGlobal((int)paths * 72), b = Marshal.AllocHGlobal((int)modes * 64);
        try { return QueryDisplayConfig(current, ref paths, a, ref modes, b, out int topology) == 0 ? (ProjectMode)topology : null; }
        finally { Marshal.FreeHGlobal(a); Marshal.FreeHGlobal(b); }
    }

    [DllImport("user32.dll")] private static extern int SetDisplayConfig(uint paths, nint pathArray, uint modes, nint modeArray, uint flags);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths, nint pathArray, ref uint modes, nint modeArray, out int topology);
}
