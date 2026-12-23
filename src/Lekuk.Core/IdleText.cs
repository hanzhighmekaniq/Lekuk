using System.Globalization;

namespace Lekuk.Core;

/// <summary>Nilai null berarti tidak tersedia.</summary>
public readonly record struct SystemSnapshot(int? Battery, int? Cpu, int? Ram);

public static class IdleText
{
    private static readonly CultureInfo Indonesian = CultureInfo.GetCultureInfo("id-ID");

    public static string Format(IdleSlot slot, DateTime now, SystemSnapshot system) => slot switch
    {
        IdleSlot.Clock => now.ToString("HH.mm", Indonesian),
        IdleSlot.Date => now.ToString("ddd, d MMM", Indonesian),
        IdleSlot.Battery => Percent("", system.Battery),
        IdleSlot.Cpu => Percent("CPU ", system.Cpu),
        IdleSlot.Ram => Percent("RAM ", system.Ram),
        _ => "",
    };

    private static string Percent(string label, int? value) => value is int v ? $"{label}{v}%" : "";
}
