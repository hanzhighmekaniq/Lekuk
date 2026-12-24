namespace Lekuk.Core.Desk;

/// <summary>Warna dalam ruang OKLab, yang jaraknya sesuai dengan beda warna yang dilihat mata.</summary>
public readonly record struct Lab(double L, double A, double B)
{
    public static Lab From(byte r, byte g, byte b)
    {
        double R = Linear(r), G = Linear(g), Bl = Linear(b);
        double l = Math.Cbrt(0.4122214708 * R + 0.5363325363 * G + 0.0514459929 * Bl), m = Math.Cbrt(0.2119034982 * R + 0.6806995451 * G + 0.1073969566 * Bl),
            s = Math.Cbrt(0.0883024619 * R + 0.2817188376 * G + 0.6299787005 * Bl);
        return new(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    public static Lab From(string hex) => Convert.FromHexString(hex.AsSpan(1)) is [var r, var g, var b] ? From(r, g, b) : throw new FormatException(hex);

    /// <summary>Nilai merah, hijau, biru dalam cahaya linear, bisa sedikit di luar 0 sampai 1.</summary>
    public (double R, double G, double B) ToLinear()
    {
        double l = L + 0.3963377774 * A + 0.2158037573 * B, m = L - 0.1055613458 * A - 0.0638541728 * B, s = L - 0.0894841775 * A - 1.2914855480 * B;
        (l, m, s) = (l * l * l, m * m * m, s * s * s);
        return (4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s, -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
    }

    public static Lab Mix(Lab a, Lab b, double t) => new(a.L + (b.L - a.L) * t, a.A + (b.A - a.A) * t, a.B + (b.B - a.B) * t);

    private static double Linear(byte v) => v / 255.0 is var x && x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
}

/// <summary>Nama warna sehari-hari untuk Kamera warna.</summary>
public static class ColorNames
{
    private static readonly (string Name, Lab Color)[] Known =
    [
        .. new[]
        {
            ("Hitam", "#0C0C0D"), ("Hitam", "#1E1E20"), ("Abu-abu tua", "#4A4A4C"), ("Abu-abu", "#808080"), ("Abu-abu muda", "#BDBDBF"), ("Putih", "#FFFFFF"), ("Putih", "#EDEDED"),
            ("Putih gading", "#F6F0DC"), ("Krem", "#EBD9B0"), ("Merah", "#E3201B"), ("Merah", "#C4161C"), ("Merah marun", "#7A1016"), ("Merah bata", "#A8432D"),
            ("Merah muda", "#FFB3C1"), ("Merah muda", "#F587A6"), ("Merah jambu", "#E84A86"), ("Salem", "#FA8A76"), ("Jingga", "#FF8A00"), ("Jingga tua", "#D25A0A"),
            ("Persik", "#FFCBA0"), ("Cokelat", "#7A4A22"), ("Cokelat muda", "#B48560"), ("Cokelat tua", "#40261A"), ("Kuning", "#FFDE00"), ("Kuning", "#F5C518"), ("Kuning muda", "#FFF3A0"),
            ("Kuning mustar", "#C99A1E"), ("Hijau limau", "#A6D23A"), ("Hijau", "#2FA043"), ("Hijau", "#00B84A"), ("Hijau", "#0A7A2A"), ("Hijau tua", "#174D2C"), ("Hijau muda", "#A5E3A5"),
            ("Hijau zaitun", "#6C7430"), ("Hijau lumut", "#8A9A5B"), ("Toska", "#17A398"), ("Toska muda", "#86E0D3"), ("Toska tua", "#0B5C5C"), ("Biru langit", "#6FC3F2"),
            ("Biru muda", "#B5DCF0"), ("Biru", "#1B6FE0"), ("Biru", "#1530F0"), ("Biru tua", "#143A85"), ("Biru dongker", "#0E1B45"), ("Biru keabuan", "#6B86A3"),
            ("Ungu", "#7E3FC9"), ("Ungu muda", "#C3A6EE"), ("Ungu tua", "#40206B"), ("Magenta", "#D426A6"),
        }.Select(x => (x.Item1, Lab.From(x.Item2))),
    ];

    public static string Find(byte r, byte g, byte b)
    {
        var color = Lab.From(r, g, b);
        return Known.MinBy(k => Distance(k.Color, color)).Name;
    }

    // Beda rona lebih menentukan nama daripada beda terang: bayangan pada benda merah tetap merah.
    private static double Distance(Lab x, Lab y) => 0.55 * Square(x.L - y.L) + 1.6 * (Square(x.A - y.A) + Square(x.B - y.B));
    private static double Square(double v) => v * v;
}
