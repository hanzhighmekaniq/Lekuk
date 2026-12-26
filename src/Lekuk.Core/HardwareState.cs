namespace Lekuk.Core;

/// <summary>Satu kartu grafis. Nilai null berarti tidak disediakan perangkatnya.</summary>
/// <param name="Discrete">Kartu tersendiri, bukan yang menyatu dengan prosesor.</param>
public sealed record GpuState(string Name, bool Discrete, int? Load, int? Temperature, int? FanRpm, double? MemoryGB)
{
    /// <summary>Komputer meja tidak memberi tahu jenis kartunya, jadi ditebak dari namanya.</summary>
    public static bool LooksDiscrete(string name) =>
        new[] { "NVIDIA", "GeForce", "Radeon RX", "Radeon Pro", "Arc A", "Arc B" }.Any(n => name.Replace("(TM)", "").Replace("(R)", "").Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Nama tanpa merek dan embel-embel: "NVIDIA GeForce RTX 4050 Laptop GPU" menjadi "RTX 4050".</summary>
    public string ShortName
    {
        get
        {
            string name = Name;
            foreach (string part in new[] { "NVIDIA ", "GeForce ", "AMD ", "Intel(R) ", "(TM)", "(R)", " Laptop GPU", " Graphics", " Series" })
                name = name.Replace(part, "", StringComparison.OrdinalIgnoreCase);
            return name.Trim() is { Length: > 0 } brief ? brief : Name;
        }
    }
}

/// <summary>Jawaban layanan pembaca kipas: putaran satu sampai empat kipas, lalu suhu prosesor. Contohnya "4200 4500 74".</summary>
public sealed record FanReading(int[] Fans, int? Temperature)
{
    public static FanReading? Parse(string text)
    {
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(p => int.TryParse(p, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : -1).ToArray();
        // Nol berarti kipasnya sedang diam, jadi tetap angka yang sah.
        if (parts.Length is < 2 or > 5 || parts[..^1].Any(rpm => rpm is < 0 or > 20000) || parts[^1] is < 0 or >= 130) return null;
        return new(parts[..^1], parts[^1] > 0 ? parts[^1] : null);
    }
}

/// <summary>Bacaan sensor komputer.</summary>
/// <param name="Temperature">Suhu dari sensor bawaan komputernya, biasanya di dekat prosesor.</param>
/// <param name="CpuGHz">Kecepatan prosesor saat ini.</param>
/// <param name="Gpus">Kartu tersendiri lebih dulu.</param>
public sealed record HardwareState(int? Temperature, double? CpuGHz, GpuState[] Gpus)
{
    public static readonly HardwareState Empty = new(null, null, []);

    /// <summary>Kartu yang diperlihatkan di tempat sempit. Selalu yang sama, supaya angkanya tidak melompat di antara dua kartu.</summary>
    public GpuState? Main => Gpus.FirstOrDefault();

    /// <summary>Mendekati batas aman laptop dan kartu grafis pada umumnya.</summary>
    public static bool IsHot(int? temperature) => temperature >= 95;

    /// <summary>Laptop yang sedang bekerja wajar di 60 sampai 80 derajat, jadi baru disebut hangat setelahnya.</summary>
    public static Heat HeatOf(int temperature) => IsHot(temperature) ? Heat.Hot : temperature >= 80 ? Heat.Warm : Heat.Normal;

    /// <summary>Putaran setiap kipas; kosong bila tidak bisa dibaca.</summary>
    public int[] Fans { get => field.Length > 0 ? field : [.. Gpus.Select(g => g.FanRpm).OfType<int>()]; init; } = [];

    /// <summary>Kipas yang berputar paling cepat.</summary>
    public int? FanRpm => Fans.Length > 0 ? Fans.Max() : null;

    /// <summary>Suhu terpanas dari sensor papan induk, dalam sepersepuluh Kelvin.</summary>
    public static int? Hottest(IEnumerable<double> zones)
    {
        // Papan induk tanpa sensor sungguhan selalu melaporkan salah satu angka ini.
        double[] fake = [2731, 2732, 2982, 3010, 3011];
        double most = zones.Where(z => z is > 2832 and < 3932 && !fake.Contains(z)).DefaultIfEmpty().Max();
        return most > 0 ? (int)Math.Round(most / 10 - 273.15) : null;
    }
}
