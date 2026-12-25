namespace Lekuk.Core.Docking;

/// <summary>Isi bar atas dan ujung Dock bergaya taskbar.</summary>
public enum BarItem { Logo, AppName, Search, Assistant, Weather, Cpu, Ram, Network, Tray, Language, Bluetooth, Wifi, Volume, Battery, Notifications, Control, Clock, Temperature, Gpu, Fan }

public enum StartStyle { Classic, Drawer }
public enum StartPlace { Auto, Left, Center, Right }
public enum StartSize { Small, Medium, Large }
public enum StageSide { Left, Right }

/// <summary>Jangkauan saat terbuka lebih lebar daripada pemicu di tepi layar.</summary>
public sealed class BarHover
{
    private long _until;
    public bool Revealed { get; private set; }

    public bool Update(long now, double distance, double height, bool hold)
    {
        if (hold || distance >= 0 && distance < (Revealed ? height + 7 : 3)) _until = now + 280;
        return Revealed = now < _until;
    }
}

public static class BarRules
{
    public static BarItem[] DefaultLeft => [BarItem.Logo, BarItem.AppName];
    public static BarItem[] DefaultRight => [BarItem.Language, BarItem.Bluetooth, BarItem.Wifi, BarItem.Volume, BarItem.Battery, BarItem.Search, BarItem.Control, BarItem.Clock];

    /// <summary>Tidak ada isi yang muncul dua kali, juga tidak di kedua sisi sekaligus.</summary>
    public static (BarItem[] Left, BarItem[] Right) Clean(BarItem[]? left, BarItem[]? right)
    {
        BarItem[] first = [.. (left ?? DefaultLeft).Where(Enum.IsDefined).Distinct()];
        return (first, [.. (right ?? DefaultRight).Where(i => Enum.IsDefined(i) && !first.Contains(i)).Distinct()]);
    }

    /// <summary>Teks gelap atau terang, menurut warna yang benar-benar terlihat di belakangnya.</summary>
    /// <param name="tint">Warna bar; dicampur dengan wallpaper sesuai kepekatannya.</param>
    /// <param name="behind">Warna rata-rata wallpaper di balik bar.</param>
    public static bool NeedsDarkText((byte R, byte G, byte B) tint, int opacity, (byte R, byte G, byte B) behind)
    {
        double k = Math.Clamp(opacity, 0, 100) / 100.0;
        double luminance = 0.2126 * Linear(Mix(tint.R, behind.R)) + 0.7152 * Linear(Mix(tint.G, behind.G)) + 0.0722 * Linear(Mix(tint.B, behind.B));
        // Kontras dengan teks gelap sama besar dengan kontras teks putih pada luminans sekitar 0,18; digeser sedikit karena teks putih lebih lazim di atas foto.
        return luminance > 0.28;

        double Mix(byte a, byte b) => (a * k + b * (1 - k)) / 255;
        static double Linear(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }
}
