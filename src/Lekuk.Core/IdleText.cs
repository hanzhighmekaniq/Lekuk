namespace Lekuk.Core;

/// <summary>Nilai null berarti tidak tersedia.</summary>
public readonly record struct SystemSnapshot(int? Battery, int? Cpu, int? Ram, int? Tasks = null, int? Water = null);

public static class IdleText
{
    public static string Format(IdleSlot slot, DateTime now, SystemSnapshot system) => slot switch
    {
        IdleSlot.Clock => now.ToString("HH.mm", Culture),
        IdleSlot.Date => now.ToString("ddd, d MMM", Culture),
        IdleSlot.Battery => Percent("", system.Battery),
        IdleSlot.Cpu => Percent("CPU ", system.Cpu),
        IdleSlot.Ram => Percent("RAM ", system.Ram),
        IdleSlot.Tasks => system.Tasks is int n ? T("{0} tugas", n) : "",
        IdleSlot.Water => Percent(T("Air") + " ", system.Water),
        _ => "",
    };

    private static string Percent(string label, int? value) => value is int v ? $"{label}{v}%" : "";
}
