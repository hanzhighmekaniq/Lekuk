using System.IO;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Bacaan daya, CPU, dan memori yang diperbarui sekali per detik untuk semua tampilan.</summary>
public sealed class SystemStats
{
    private readonly SystemLoad _load = new();
    private readonly NetworkSpeed _network = new();
    private DateTime _diskAt;
    private int _networkWanted, _sensorsWanted;
    private readonly HardwareSensors _sensors = new();
    private bool _reading, _sampled;
    private DateTime _readAt;

    public PowerState Power { get; private set; } = PowerInfo.Read();
    public int? Cpu { get; private set; }
    public MemoryState? Memory { get; private set; }
    /// <summary>Kecepatan internet dalam byte per detik; hanya diukur selama ada tampilan yang memintanya.</summary>
    public (double Down, double Up)? Network { get; private set; }
    public (double UsedGB, double TotalGB)? Disk { get; private set; }
    /// <summary>Suhu, kipas, dan GPU; hanya dibaca selama ada tampilan yang memintanya.</summary>
    public HardwareState Hardware { get; private set; } = HardwareState.Empty;
    public const int MostGpus = 2, MostFans = 4;
    /// <summary>Satu menit terakhir. Yang berasal dari sensor hanya terisi selama ada tampilan yang memintanya.</summary>
    public LoadHistory CpuPast { get; } = new();
    public LoadHistory MemoryPast { get; } = new();
    public LoadHistory TemperaturePast { get; } = new();
    public LoadHistory GpuTemperaturePast { get; } = new();
    public LoadHistory[] GpuPast { get; } = [.. Enumerable.Range(0, MostGpus).Select(_ => new LoadHistory())];
    public LoadHistory[] FanPast { get; } = [.. Enumerable.Range(0, MostFans).Select(_ => new LoadHistory())];
    /// <summary>Suhu tertinggi sejak HanzDeck dibuka.</summary>
    public int? Hottest { get; private set; }
    public int? HottestGpu { get; private set; }

    public SystemSnapshot Snapshot => new(Power.Percent, Cpu, Memory?.Percent) { Temperature = Hardware.Temperature, Gpu = Hardware.Main?.Load, GpuTemperature = Hardware.Main?.Temperature };

    public static string? Degrees(int? celsius) => celsius is { } c ? $"{c}°" : null;

    public static string SpeedText(double? bytes) => bytes switch
    {
        null => "…",
        >= 1e6 => L.Fixed(string.Create(L.Culture, $"{bytes / 1e6:0.0} {L.T("MB/s")}")),
        _ => L.Fixed($"{Math.Round(bytes.Value / 1e3)} {L.T("KB/s")}"),
    };

    public void Sample()
    {
        Power = PowerInfo.Read();
        Cpu = _load.SampleCpu() ?? Cpu;
        Memory = SystemLoad.ReadMemory();
        bool sensing = _sensorsWanted > 0 || _sampled;
        if (_sensorsWanted > 0) { _sensorsWanted--; ReadSensors(); }
        Remember(DateTime.Now, sensing ? Hardware : HardwareState.Empty);
        if (_networkWanted > 0) { _networkWanted--; Network = _network.Sample() ?? Network; }
    }

    internal void Remember(DateTime now, HardwareState hardware)
    {
        CpuPast.Add(now, Cpu);
        MemoryPast.Add(now, Memory?.Percent);
        TemperaturePast.Add(now, hardware.Temperature);
        GpuTemperaturePast.Add(now, hardware.Main?.Temperature);
        for (int i = 0; i < MostGpus; i++) GpuPast[i].Add(now, hardware.Gpus.ElementAtOrDefault(i)?.Load);
        for (int i = 0; i < MostFans; i++) FanPast[i].Add(now, i < hardware.Fans.Length ? hardware.Fans[i] : null);
        if (hardware.Temperature is { } t) Hottest = Math.Max(Hottest ?? t, t);
        if (hardware.Main?.Temperature is { } g) HottestGpu = Math.Max(HottestGpu ?? g, g);
    }

    /// <summary>Dipanggil tampilan yang memperlihatkan suhu, kipas, atau GPU, setiap kali menggambar.</summary>
    public void WantSensors()
    {
        bool first = _sensorsWanted == 0;
        _sensorsWanted = 3;
        if (first) ReadSensors();
    }

    // Di latar belakang: membuka sensornya pertama kali bisa memakan seperempat detik.
    private async void ReadSensors()
    {
        if (_reading || _sampled || DateTime.Now - _readAt < TimeSpan.FromSeconds(1.5)) return;
        _reading = true;
        bool onBattery = !Power.PluggedIn;
        try
        {
            var state = await Task.Run(() =>
            {
                var read = _sensors.Read(onBattery);
                // Suhu dari firmware laptop diukur di prosesornya, lebih tepat daripada sensor papan induk.
                return SensorService.IsInstalled && SensorService.Read() is { } fans ? read with { Fans = fans.Fans, Temperature = fans.Temperature ?? read.Temperature } : read;
            });
            // Beban GPU baru diketahui pada bacaan kedua.
            if (!_sampled) Hardware = state;
            _readAt = DateTime.Now;
        }
        finally { _reading = false; }
    }

    /// <summary>Dipanggil tampilan yang memperlihatkan jaringan dan disk, setiap kali menggambar.</summary>
    public void WantDetails()
    {
        _networkWanted = 3;
        if (DateTime.Now - _diskAt < TimeSpan.FromMinutes(1)) return;
        _diskAt = DateTime.Now;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            Disk = ((drive.TotalSize - drive.TotalFreeSpace) / 1e9, drive.TotalSize / 1e9);
        }
        catch (IOException) { Disk = null; }
    }

    /// <summary>Data contoh untuk memeriksa tampilan.</summary>
    public void Set((double, double) network) => Network = network;
    public void Set(HardwareState hardware) => (Hardware, _sampled) = (hardware, true);
}
