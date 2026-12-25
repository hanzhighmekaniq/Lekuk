namespace Lekuk.Core;

/// <summary>Nilai null berarti tidak tersedia.</summary>
public readonly record struct SystemSnapshot(int? Battery, int? Cpu, int? Ram, int? Tasks = null, int? Water = null)
{
    /// <summary>Suhu komputer dalam derajat Celsius.</summary>
    public int? Temperature { get; init; }
    public int? Gpu { get; init; }
    public int? GpuTemperature { get; init; }
}

public static class IdleText
{
    public static string Format(IdleSlot slot, DateTime now, SystemSnapshot system) => slot switch
    {
        IdleSlot.Clock => L.Clock(now),
        IdleSlot.Date => Capital(Date(now, "ddd, d MMM")),
        IdleSlot.Battery => Percent("", system.Battery),
        IdleSlot.Cpu => Percent("CPU ", system.Cpu),
        IdleSlot.Ram => Percent("RAM ", system.Ram),
        IdleSlot.Temperature => system.Temperature is int t ? $"{t}°" : "",
        IdleSlot.Gpu => Percent("GPU ", system.Gpu),
        IdleSlot.GpuTemperature => system.GpuTemperature is int g ? $"GPU {g}°" : "",
        IdleSlot.Tasks => system.Tasks is int n ? T("{0} tugas", n) : "",
        IdleSlot.Water => Percent(T("Air") + " ", system.Water),
        _ => "",
    };

    private static string Percent(string label, int? value) => value is int v ? $"{label}{v}%" : "";
}
