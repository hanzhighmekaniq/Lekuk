namespace Lekuk.Core;

/// <summary>Angka tiap detik selama satu menit terakhir, untuk grafik kecil. Yang terbaru di ujung.</summary>
public sealed class LoadHistory
{
    public const int Seconds = 60;
    // Satu detik yang terlewat karena komputer sibuk disambung; lebih dari ini berarti memang tidak ada datanya, misalnya setelah tidur.
    private const int Bridge = 3;

    private readonly double?[] _values = new double?[Seconds + 1];
    private long _last;

    /// <summary>Indeks 0 adalah satu menit lalu; null berarti tidak ada datanya.</summary>
    public IReadOnlyList<double?> Values => _values;

    public void Add(DateTime at, double? value)
    {
        long second = at.Ticks / TimeSpan.TicksPerSecond, passed = second - _last;
        if (passed < 0 || passed > Seconds) Array.Clear(_values);
        else if (passed > 0)
        {
            int steps = (int)passed;
            Array.Copy(_values, steps, _values, 0, _values.Length - steps);
            for (int i = _values.Length - steps; i < _values.Length; i++) _values[i] = steps <= Bridge ? value : null;
        }
        (_values[^1], _last) = (value, second);
    }
}

public enum Heat { Normal, Warm, Hot }

/// <summary>Beban satu proses.</summary>
/// <param name="Path">Berkas programnya; kosong bila Windows menolak menunjukkannya.</param>
/// <param name="Cpu">Persen dari seluruh prosesor.</param>
/// <param name="Memory">Byte memori yang hanya dipakai proses ini, seperti di Task Manager.</param>
/// <param name="Gpu">Persen mesin GPU yang paling sibuk.</param>
public sealed record ProcessUse(string Name, string Path, double Cpu, long Memory, double Gpu);

public enum AppRank { Cpu, Memory, Gpu, Heat }

/// <summary>Beban satu aplikasi: semua prosesnya dijumlahkan, karena satu browser saja bisa puluhan proses.</summary>
public sealed record AppUse(string Name, string Path, double Cpu, long Memory, double Gpu)
{
    public const string Windows = "Windows";

    // Bagian dari Windows sendiri; satu baris saja, karena namanya tidak berarti apa-apa bagi pengguna dan tidak bisa ditutup.
    private static readonly HashSet<string> Parts = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Secure System", "Memory Compression", "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "LsaIso.exe",
        "svchost.exe", "fontdrvhost.exe", "dwm.exe", "sihost.exe", "RuntimeBroker.exe", "taskhostw.exe", "ctfmon.exe", "conhost.exe", "WmiPrvSE.exe", "spoolsv.exe", "audiodg.exe",
    };

    public string Key => Path.Length > 0 ? Path : Name;

    public double By(AppRank rank) => rank switch { AppRank.Cpu => Cpu, AppRank.Memory => Memory, AppRank.Gpu => Gpu, _ => Cpu + Gpu };

    public static AppUse[] Group(IEnumerable<ProcessUse> processes) =>
    [
        .. processes.GroupBy(p => Parts.Contains(p.Name) ? "" : p.Path.Length > 0 ? p.Path : p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUse(g.Key.Length == 0 ? Windows : Short(g.First().Name), g.Key.Length == 0 ? "" : g.First().Path,
                Math.Min(100, g.Sum(p => p.Cpu)), g.Sum(p => p.Memory), Math.Min(100, g.Sum(p => p.Gpu)))),
    ];

    /// <summary>Yang paling boros lebih dulu. Yang nyaris tidak memakai apa-apa tidak ikut, supaya daftarnya hanya berisi yang berarti.</summary>
    public static AppUse[] Top(IEnumerable<AppUse> apps, AppRank rank, int most)
    {
        double least = rank == AppRank.Memory ? 10_000_000 : 0.5;
        return [.. apps.Where(a => a.By(rank) >= least).OrderByDescending(a => a.By(rank)).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Take(most)];
    }

    /// <summary>Urutan untuk ditampilkan. Selama mouse di atas daftarnya, tidak ada baris yang berpindah, supaya tombol tutupnya tidak salah sasaran.</summary>
    /// <returns>Null untuk baris yang aplikasinya sudah tidak ada.</returns>
    public static AppUse?[] Arrange(IReadOnlyList<string> shown, IReadOnlyList<AppUse> all, AppRank rank, int most, bool hold)
    {
        if (!hold || shown.Count == 0) return [.. Top(all, rank, most)];
        return [.. shown.Select(key => all.FirstOrDefault(a => a.Key == key))];
    }

    private static string Short(string name) => name.Equals("MsMpEng.exe", StringComparison.OrdinalIgnoreCase) ? "Microsoft Defender" : name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
