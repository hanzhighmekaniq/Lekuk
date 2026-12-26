using System.Diagnostics;
using System.Runtime.InteropServices;
using Lekuk.Core;

namespace Lekuk.Windows;

/// <summary>Beban tiap proses dan tiap inti prosesor. Dibaca sekaligus dari Windows, jadi tidak perlu membuka proses satu per satu atau izin administrator.</summary>
/// <remarks>Dipakai dari satu thread latar saja, dan hanya selama ada panel yang memperlihatkannya.</remarks>
public sealed class ProcessLoad : IDisposable
{
    private const int ProcessInformation = 5, ProcessorPerformance = 8, TooSmall = unchecked((int)0xC0000004), CoreSize = 48;

    private sealed record Known(string Name, string Path);

    private readonly Dictionary<(int Id, long Created), Known> _known = [];
    private Dictionary<(int Id, long Created), long> _times = [];
    private long _at;
    private (long Idle, long Total)[] _cores = [];
    private nint _query, _engines;
    private bool _opened;
    private int _size = 1 << 20;

    /// <summary>Beban sejak panggilan sebelumnya. Pada panggilan pertama hanya memorinya yang sudah diketahui.</summary>
    public ProcessUse[] Read(bool gpu)
    {
        var graphics = gpu ? Graphics() : [];
        nint buffer = Marshal.AllocHGlobal(_size);
        try
        {
            int status;
            while ((status = NtQuerySystemInformation(ProcessInformation, buffer, _size, out int needed)) == TooSmall && _size < 1 << 26)
            {
                _size = Math.Max(_size * 2, needed + (1 << 16));
                buffer = Marshal.ReAllocHGlobal(buffer, _size);
            }
            if (status != 0) return [];
            long now = Stopwatch.GetTimestamp();
            // Waktu proses dihitung per inti, sedangkan persennya dari seluruh prosesor.
            double whole = _at == 0 ? 0 : Stopwatch.GetElapsedTime(_at, now).Ticks * (double)Environment.ProcessorCount;
            var (list, times) = (new List<ProcessUse>(), new Dictionary<(int, long), long>());
            for (nint p = buffer; ;)
            {
                int id = (int)Marshal.ReadIntPtr(p, 80), next = Marshal.ReadInt32(p);
                if (id != 0) // 0 adalah waktu menganggur
                {
                    var key = (id, Marshal.ReadInt64(p, 32));
                    long time = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);
                    times[key] = time;
                    if (!_known.TryGetValue(key, out var known))
                    {
                        int length = (ushort)Marshal.ReadInt16(p, 56) / 2;
                        nint text = Marshal.ReadIntPtr(p, 64);
                        _known[key] = known = new(length > 0 && text != 0 ? Marshal.PtrToStringUni(text, length) : "System", PathOf(id));
                    }
                    double cpu = whole > 0 && _times.TryGetValue(key, out long before) ? Math.Clamp((time - before) / whole * 100, 0, 100) : 0;
                    list.Add(new(known.Name, known.Path, cpu, Marshal.ReadInt64(p, 8), graphics.GetValueOrDefault(id)));
                }
                if (next == 0) break;
                p += next;
            }
            (_times, _at) = (times, now);
            foreach (var gone in _known.Keys.Where(k => !times.ContainsKey(k)).ToList()) _known.Remove(gone);
            return [.. list];
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>Persen beban tiap inti sejak panggilan sebelumnya; kosong pada panggilan pertama.</summary>
    public double[] Cores()
    {
        int count = Math.Min(64, Environment.ProcessorCount), size = count * CoreSize;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQuerySystemInformation(ProcessorPerformance, buffer, size, out int used) != 0) return [];
            var now = new (long Idle, long Total)[used / CoreSize];
            // Waktu kernel sudah termasuk waktu menganggur.
            for (int i = 0; i < now.Length; i++) now[i] = (Marshal.ReadInt64(buffer, i * CoreSize), Marshal.ReadInt64(buffer, i * CoreSize + 8) + Marshal.ReadInt64(buffer, i * CoreSize + 16));
            var before = _cores;
            _cores = now;
            if (before.Length != now.Length) return [];
            return [.. now.Zip(before, (n, b) => n.Total <= b.Total ? 0 : Math.Clamp(100.0 * (n.Total - b.Total - (n.Idle - b.Idle)) / (n.Total - b.Total), 0, 100))];
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>Nama yang ditulis pembuat programnya, misalnya "Google Chrome" untuk chrome.exe; kosong bila tidak ada.</summary>
    public static string Describe(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    /// <summary>Beban GPU per proses, dari penghitung yang sama dengan Task Manager: mesin yang paling sibuk.</summary>
    private Dictionary<int, double> Graphics()
    {
        var found = new Dictionary<int, double>();
        if (!_opened)
        {
            _opened = true;
            if (HardwareSensors.PdhOpenQuery(null, 0, out _query) != 0) _query = 0;
            else if (HardwareSensors.PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _engines) != 0) _engines = 0;
        }
        if (_engines == 0 || HardwareSensors.PdhCollectQueryData(_query) != 0) return found;
        foreach (var (name, value) in HardwareSensors.Values(_engines))
        {
            // Contohnya "pid_1234_luid_0x0_0xE5A1_phys_0_eng_0_engtype_3D".
            var parts = name.Split('_', 3);
            if (parts.Length == 3 && int.TryParse(parts[1], out int id)) found[id] = Math.Max(found.GetValueOrDefault(id), value);
        }
        return found;
    }

    private static string PathOf(int process)
    {
        nint handle = OpenProcess(0x1000, false, process);
        if (handle == 0) return "";
        try
        {
            var text = new char[1024];
            int length = text.Length;
            return QueryFullProcessImageName(handle, 0, text, ref length) ? new(text, 0, length) : "";
        }
        finally { CloseHandle(handle); }
    }

    public void Dispose()
    {
        if (_query != 0) HardwareSensors.PdhCloseQuery(_query);
        (_query, _engines) = (0, 0);
    }

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int kind, nint buffer, int size, out int needed);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint process, uint flags, [Out] char[] name, ref int length);
}
