using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Lekuk.Sensor;

/// <summary>Sensor laptop lewat firmware pabriknya. Hanya fungsi baca yang dipanggil; kipasnya tidak pernah diatur.</summary>
/// <remarks>
/// Tiap merek punya fungsinya sendiri. Nomornya mengikuti driver Linux: lenovo-wmi, acer-wmi, dan asus-wmi.
/// HP sengaja tidak ada: menanyakan kipasnya bisa ikut mengubah mode pendinginnya.
/// </remarks>
public sealed class Fans
{
    private const uint MostRpm = 20000;

    private Func<uint[]>? _source;

    /// <returns>Putaran tiap kipas lalu suhu prosesor, dipisah spasi: "4200 4500 74". Suhu nol berarti tidak diketahui.</returns>
    /// <exception cref="InvalidOperationException">Komputer ini tidak menyediakannya.</exception>
    public string Read()
    {
        if (_source is null)
        {
            foreach (var source in new Func<Func<uint[]>>[] { Lenovo, Acer, Asus })
            {
                try
                {
                    var found = source();
                    Check(found());
                    _source = found;
                    break;
                }
                catch (Exception) { } // bukan merek ini, atau modelnya tidak menyediakan
            }
        }
        if (_source is null) throw new InvalidOperationException("Tidak ada sensor.");
        return string.Join(" ", Check(_source()).Select(n => n.ToString(CultureInfo.InvariantCulture)));
    }

    private static uint[] Check(uint[] values) => values.Length > 1 && values.Take(values.Length - 1).All(rpm => rpm <= MostRpm) ? values : throw new InvalidOperationException("Angkanya tidak masuk akal.");

    private static Func<uint[]> Lenovo()
    {
        var read = Firmware.Method("DC2A8805-3A8C-41BA-A6F7-092E0089CD3B", 17);
        return () => [(uint)read(0x04030001), (uint)read(0x04030002), (uint)read(0x05040000)];
    }

    private static Func<uint[]> Acer()
    {
        var read = Firmware.Method("7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56", 5);
        var sensors = AcerFans(read(0));
        if (sensors.Length == 0) throw new InvalidOperationException("Tidak ada kipas.");
        return () => [.. sensors.Select(id => AcerValue(read(1 | id << 8))), AcerValue(read(1 | 1 << 8))];
    }

    /// <summary>Daftar sensor kipas yang ada: 2 untuk prosesor, 6 untuk GPU.</summary>
    public static uint[] AcerFans(ulong supported) => [.. new uint[] { 2, 6 }.Where(id => (AcerRaw(supported) >> 16 & 1ul << (int)id - 1) != 0)];

    public static uint AcerValue(ulong answer) => (uint)(AcerRaw(answer) & 0xFFFF);

    // Delapan bit terbawah adalah status; selain nol berarti gagal.
    private static ulong AcerRaw(ulong answer) => (answer & 0xFF) == 0 ? answer >> 8 : throw new InvalidOperationException("Sensor menolak.");

    private static Func<uint[]> Asus()
    {
        var read = Firmware.Method("97845ED0-4E6D-11DE-8A39-0800200C9A66", 0x53545344);
        var fans = new List<uint>();
        foreach (uint id in new uint[] { 0x00110013, 0x00110014, 0x00110031 })
            if (AsusRpm(read(id)) is not null) fans.Add(id);
        if (fans.Count == 0) throw new InvalidOperationException("Tidak ada kipas.");
        return () => [.. fans.Select(id => AsusRpm(read(id)) ?? 0), 0];
    }

    /// <summary>Putarannya dalam ratusan. Null bila kipasnya tidak ada.</summary>
    public static uint? AsusRpm(ulong answer) => answer < 0xFFFFFFFE && (answer & 0x10000) != 0 && (answer & 0xFFFF) * 100 is var rpm and <= MostRpm ? (uint)rpm : null;
}
