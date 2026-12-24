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
    private int _networkWanted;

    public PowerState Power { get; private set; } = PowerInfo.Read();
    public int? Cpu { get; private set; }
    public MemoryState? Memory { get; private set; }
    /// <summary>Kecepatan internet dalam byte per detik; hanya diukur selama ada tampilan yang memintanya.</summary>
    public (double Down, double Up)? Network { get; private set; }
    public (double UsedGB, double TotalGB)? Disk { get; private set; }
    public SystemSnapshot Snapshot => new(Power.Percent, Cpu, Memory?.Percent);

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
        if (_networkWanted > 0) { _networkWanted--; Network = _network.Sample() ?? Network; }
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
}
