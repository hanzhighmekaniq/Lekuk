using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Bacaan daya, CPU, dan memori yang diperbarui sekali per detik untuk semua tampilan.</summary>
public sealed class SystemStats
{
    private readonly SystemLoad _load = new();

    public PowerState Power { get; private set; } = PowerInfo.Read();
    public int? Cpu { get; private set; }
    public MemoryState? Memory { get; private set; }
    public SystemSnapshot Snapshot => new(Power.Percent, Cpu, Memory?.Percent);

    public void Sample()
    {
        Power = PowerInfo.Read();
        Cpu = _load.SampleCpu() ?? Cpu;
        Memory = SystemLoad.ReadMemory();
    }
}
