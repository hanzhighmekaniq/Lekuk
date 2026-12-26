using System.Runtime.InteropServices;
using System.Text;
using Lekuk.Core;

namespace Lekuk.Windows;

/// <summary>Suhu, kipas, dan pemakaian GPU dari sumber yang juga dipakai Task Manager. Tidak perlu driver tambahan atau izin administrator.</summary>
/// <remarks>Dipakai dari satu thread latar saja. Yang tidak disediakan perangkatnya bernilai null, bukan nol.</remarks>
public sealed class HardwareSensors : IDisposable
{
    private const int QueryRegistry = 8, QueryType = 15, QueryPerformance = 62, StatAdapter = 0, StatNode = 5;
    // Ukuran dan letak bagian D3DKMT_QUERYSTATISTICS pada Windows 64-bit.
    private const int StatSize = 0x328, StatResult = 24, StatQuery = 0x320;

    private sealed record Adapter(uint Handle, long Luid, string Name, bool Discrete, int Nodes)
    {
        public long[] Running { get; } = new long[Nodes];
        public long At { get; set; }
    }

    private List<Adapter>? _adapters;
    private nint _query, _zones, _speed, _base, _memory;

    public HardwareState Read(bool onBattery)
    {
        if (_adapters is null)
        {
            _adapters = FindAdapters();
            OpenCounters();
            // Beban dan kecepatan dihitung dari selisih dua bacaan, jadi yang pertama hanya patokan.
            foreach (var adapter in _adapters) Load(adapter);
            if (_query != 0) PdhCollectQueryData(_query);
            Thread.Sleep(250);
        }
        if (_query != 0) PdhCollectQueryData(_query);
        var memory = _query == 0 ? [] : Values(_memory);
        var gpus = _adapters.Select(a => ReadGpu(a, memory, onBattery)).ToArray();

        double? performance = Values(_speed).Select(v => (double?)v.Value).FirstOrDefault(), nominal = Values(_base).Select(v => (double?)v.Value).FirstOrDefault();
        return new(HardwareState.Hottest(Values(_zones).Select(v => v.Value)), performance is > 0 && nominal is > 0 ? performance * nominal / 100_000 : null, gpus);
    }

    private static GpuState ReadGpu(Adapter a, List<(string Name, double Value)> memory, bool onBattery)
    {
        int? load = Load(a);
        string key = $"luid_0x{(int)(a.Luid >> 32):X8}_0x{(uint)a.Luid:X8}";
        double? used = memory.Where(m => m.Name.StartsWith(key, StringComparison.OrdinalIgnoreCase)).Select(m => (double?)m.Value).Sum();
        var state = new GpuState(a.Name, a.Discrete, load, null, null, used > 0 ? used / 1073741824 : null);
        // Menanyakan sensor bisa membangunkan GPU yang sedang tidur, padahal di baterai itu boros.
        if (onBattery && a.Discrete && load is null or 0) return state;
        var perf = new PerformanceData();
        if (Ask(a.Handle, QueryPerformance, ref perf) != 0) return state;
        return state with { Temperature = perf.Temperature is > 0 and < 1300 ? (int)Math.Round(perf.Temperature / 10.0) : null, FanRpm = perf.FanRpm is > 0 and < 20000 ? (int)perf.FanRpm : null };
    }

    /// <summary>Mesin GPU yang paling sibuk, seperti angka utama di Task Manager. Null pada bacaan pertama.</summary>
    private static int? Load(Adapter a)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp(), before = a.At;
        double most = 0;
        for (int i = 0; i < a.Nodes; i++)
        {
            if (Statistics(a.Luid, StatNode, i) is not { } result) continue;
            long running = BitConverter.ToInt64(result, StatResult);
            if (before != 0) most = Math.Max(most, (running - a.Running[i]) / 1e7);
            a.Running[i] = running;
        }
        a.At = now;
        return before == 0 ? null : (int)Math.Round(Math.Clamp(most / System.Diagnostics.Stopwatch.GetElapsedTime(before, now).TotalSeconds * 100, 0, 100));
    }

    private static List<Adapter> FindAdapters()
    {
        var found = new List<Adapter>();
        try
        {
            var list = new AdapterList();
            if (D3DKMTEnumAdapters2(ref list) != 0 || list.Count == 0) return found;
            var infos = new AdapterInfo[list.Count];
            var pin = GCHandle.Alloc(infos, GCHandleType.Pinned);
            try
            {
                list.Adapters = pin.AddrOfPinnedObject();
                if (D3DKMTEnumAdapters2(ref list) != 0) return found;
            }
            finally { pin.Free(); }
            foreach (var info in infos.Take((int)list.Count))
            {
                uint type = 0;
                Ask(info.Handle, QueryType, ref type);
                bool renders = (type & 1) != 0, software = (type & 4) != 0;
                string name = NameOf(info.Handle);
                int nodes = Statistics(info.Luid, StatAdapter, 0) is { } stats ? BitConverter.ToInt32(stats, StatResult + 4) : 0;
                // Satu kartu bisa terdaftar lebih dari sekali, misalnya untuk layar virtual.
                if (!renders || software || name.Length == 0 || nodes is <= 0 or > 64 || found.Exists(f => f.Name == name)) { Close(info.Handle); continue; }
                found.Add(new(info.Handle, info.Luid, name, (type & 16) != 0 || GpuState.LooksDiscrete(name), nodes));
            }
        }
        catch (EntryPointNotFoundException) { }
        return [.. found.OrderByDescending(a => a.Discrete)];
    }

    private static string NameOf(uint adapter)
    {
        var text = new byte[4 * 260 * 2];
        var pin = GCHandle.Alloc(text, GCHandleType.Pinned);
        try
        {
            var query = new AdapterQuery { Adapter = adapter, Type = QueryRegistry, Data = pin.AddrOfPinnedObject(), Size = (uint)text.Length };
            return D3DKMTQueryAdapterInfo(ref query) != 0 ? "" : Encoding.Unicode.GetString(text, 0, 520).Split('\0')[0].Trim();
        }
        finally { pin.Free(); }
    }

    private static int Ask<T>(uint adapter, int type, ref T data) where T : struct
    {
        int size = Marshal.SizeOf<T>();
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(data, buffer, false);
            var query = new AdapterQuery { Adapter = adapter, Type = type, Data = buffer, Size = (uint)size };
            int status = D3DKMTQueryAdapterInfo(ref query);
            if (status == 0) data = Marshal.PtrToStructure<T>(buffer);
            return status;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static byte[]? Statistics(long luid, int type, int node)
    {
        var data = new byte[StatSize];
        BitConverter.TryWriteBytes(data.AsSpan(0), type);
        BitConverter.TryWriteBytes(data.AsSpan(4), luid);
        BitConverter.TryWriteBytes(data.AsSpan(StatQuery), node);
        return D3DKMTQueryStatistics(data) == 0 ? data : null;
    }

    private static void Close(uint adapter) => D3DKMTCloseAdapter(ref adapter);

    private void OpenCounters()
    {
        if (PdhOpenQuery(null, 0, out _query) != 0) { _query = 0; return; }
        _zones = Add(@"\Thermal Zone Information(*)\High Precision Temperature");
        _speed = Add(@"\Processor Information(_Total)\% Processor Performance");
        _base = Add(@"\Processor Information(_Total)\Processor Frequency");
        _memory = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
        nint Add(string path) => PdhAddEnglishCounter(_query, path, 0, out nint counter) == 0 ? counter : 0;
    }

    internal static List<(string Name, double Value)> Values(nint counter)
    {
        var list = new List<(string, double)>();
        if (counter == 0) return list;
        const uint asDouble = 0x200 | 0x8000; // PDH_FMT_NOCAP100: prosesor yang sedang ngebut melewati 100%
        int size = 0;
        PdhGetFormattedCounterArray(counter, asDouble, ref size, out int count, 0);
        if (size <= 0) return list;
        nint buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, asDouble, ref size, out count, buffer) != 0) return list;
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * Marshal.SizeOf<CounterItem>());
                if (item.Status is 0 or 1) list.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return list;
    }

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
        foreach (var adapter in _adapters ?? []) Close(adapter.Handle);
        _adapters = null;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct AdapterInfo { public uint Handle; public long Luid; public uint Sources; public int Precise; }
    [StructLayout(LayoutKind.Sequential)] private struct AdapterList { public uint Count; public nint Adapters; }
    [StructLayout(LayoutKind.Sequential)] private struct AdapterQuery { public uint Adapter; public int Type; public nint Data; public uint Size; }
    [StructLayout(LayoutKind.Sequential)] private struct PerformanceData
    {
        public uint Physical;
        public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOc, MemoryBandwidth, PcieBandwidth;
        /// <summary>Suhu dalam sepersepuluh derajat Celsius, daya dalam sepersepuluh persen.</summary>
        public uint FanRpm, Power, Temperature;
        public byte PowerState;
    }
    [StructLayout(LayoutKind.Sequential)] private struct CounterItem { public nint Name; public uint Status; public double Value; }

    [DllImport("gdi32.dll")] private static extern int D3DKMTEnumAdapters2(ref AdapterList list);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(ref AdapterQuery query);
    [DllImport("gdi32.dll")] private static extern int D3DKMTQueryStatistics([In, Out] byte[] query);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref uint adapter);
    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)] internal static extern int PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)] internal static extern int PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] internal static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] private static extern int PdhGetFormattedCounterArray(nint counter, uint format, ref int size, out int count, nint items);
    [DllImport("pdh.dll")] internal static extern int PdhCloseQuery(nint query);
}
