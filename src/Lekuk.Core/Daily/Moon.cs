namespace Lekuk.Core.Daily;

/// <summary>Fase bulan, dihitung dari lamanya satu putaran bulan. Bisa meleset beberapa jam, tidak terlihat di gambar sekecil ini.</summary>
/// <param name="Age">0 sampai 1: 0 bulan baru, 0,5 purnama.</param>
public readonly record struct Moon(double Age)
{
    private const double Month = 29.530588853;
    private static readonly DateTime New = new(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

    public static Moon At(DateTimeOffset time)
    {
        double turns = (time.UtcDateTime - New).TotalDays / Month;
        return new(turns - Math.Floor(turns));
    }

    /// <summary>Bagian yang terang, 0 sampai 1.</summary>
    public double Lit => (1 - Math.Cos(2 * Math.PI * Age)) / 2;
    public bool IsGrowing => Age < 0.5;
    public int DaysToFull => (int)Math.Round((Age <= 0.5 ? 0.5 - Age : 1.5 - Age) * Month);

    public string Name => ((int)Math.Floor(Age * 8 + 0.5) % 8) switch
    {
        0 => "Bulan baru", 1 => "Sabit muda", 2 => "Kuartal pertama", 3 => "Cembung muda", 4 => "Bulan purnama", 5 => "Cembung tua", 6 => "Kuartal terakhir", _ => "Sabit tua",
    };
}
