using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public readonly record struct MemoryState(int Percent, double UsedGB, double TotalGB);

public sealed class SystemLoad
{
    private long _idle, _total;

    /// <summary>Beban CPU sejak panggilan sebelumnya; null pada panggilan pertama.</summary>
    public int? SampleCpu()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return null;
        long total = kernel + user; // waktu kernel sudah termasuk idle
        long idleDelta = idle - _idle, totalDelta = total - _total;
        bool first = _total == 0;
        (_idle, _total) = (idle, total);
        if (first || totalDelta <= 0) return null;
        return (int)Math.Round(Math.Clamp(100.0 * (totalDelta - idleDelta) / totalDelta, 0, 100));
    }

    public static MemoryState? ReadMemory()
    {
        var s = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref s)) return null;
        const double gb = 1L << 30;
        return new((int)s.dwMemoryLoad, (s.ullTotalPhys - s.ullAvailPhys) / gb, s.ullTotalPhys / gb);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile,
            ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
}
