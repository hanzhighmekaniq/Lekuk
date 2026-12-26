namespace Lekuk.Core;

/// <summary>Yang dilakukan notch selama aplikasi lain memakai layar penuh.</summary>
public enum FullscreenMode { Hide, Thin, Keep }
/// <summary>Bentuk notch saat tertutup: tiga slot, jam saja, atau garis tipis.</summary>
public enum ClosedLook { Full, Minimal, Thin, Hidden }
/// <summary>Isian latar: satu warna, gradien yang nyaris tak terlihat, atau gradien dua warna.</summary>
public enum SurfaceFill { Plain, Soft, Full }

/// <param name="Fullscreen">Aplikasi lain memakai layar penuh di layar tempat notch berada.</param>
/// <param name="Browser">Aplikasi layar penuh itu peramban.</param>
/// <param name="Split">Dua jendela berbagi layar kiri dan kanan.</param>
/// <param name="Glancing">Notch sedang mengintip sebentar.</param>
public readonly record struct NotchScene(bool Fullscreen, bool Browser, bool Split, bool Glancing);

public static class NotchRules
{
    /// <summary>Lebar panel yang terbuka, sama untuk setiap halaman dan peringatan; notch tidak boleh digeser sampai panelnya keluar layar.</summary>
    public const double PanelWidth = 700;
    public static readonly int[] GlanceChoices = [0, 5, 10, 15, 30, 60];
    public static readonly TimeSpan GlanceTime = TimeSpan.FromSeconds(6);

    public static readonly string[] Browsers = ["chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "arc", "zen", "librewolf", "waterfox", "chromium", "thorium", "floorp", "iexplore", "duckduckgo"];

    public static bool IsBrowser(string path) => Browsers.Contains(Path.GetFileNameWithoutExtension(path).ToLowerInvariant());

    public static ClosedLook Look(AppSettings s, NotchScene scene)
    {
        bool special = scene.Fullscreen && (!scene.Browser || s.FullscreenBrowsers);
        if (special && s.Fullscreen == FullscreenMode.Hide) return ClosedLook.Hidden;
        if (special && s.Fullscreen == FullscreenMode.Thin || scene.Split && s.ThinOnSplit) return scene.Glancing ? ClosedLook.Full : ClosedLook.Thin;
        return s.NotchMinimal && !scene.Glancing ? ClosedLook.Minimal : ClosedLook.Full;
    }

    /// <summary>Jarak antar intipan untuk bentuk ini; 0 berarti tidak mengintip.</summary>
    public static int GlanceEvery(AppSettings s, ClosedLook look) => look switch { ClosedLook.Hidden => 0, ClosedLook.Thin => s.GlanceMinutes, _ => s.PeekMinutes };

    /// <summary>Skala dalam persen; 0 memilih sendiri menurut lebar layar setelah skala Windows.</summary>
    public static int Scale(int percent, double screenWidth) => percent > 0 ? percent : screenWidth switch { >= 3000 => 150, >= 2400 => 130, >= 1900 => 115, _ => 100 };

    /// <summary>Tinggi notch tertutup sebelum diperbesar. Notch yang menempel di layar yang punya bar atas setinggi bar itu, supaya tepi bawahnya rata.</summary>
    public static double ClosedHeight(AppSettings s, bool primary, double scale) =>
        FollowsBar(s) && (primary || s.BarAllScreens) ? s.BarHeight / scale : s.ClosedHeight;

    public static bool FollowsBar(AppSettings s) => s is { BarOn: true, Style: NotchStyle.Attached };

    /// <summary>Geseran dari tengah layar yang masih menyisakan tempat untuk panelnya.</summary>
    public static double Offset(double wanted, double screenWidth, double scale)
    {
        double most = Math.Max(0, (screenWidth - PanelWidth * scale) / 2);
        return Math.Abs(wanted) < 12 ? 0 : Math.Clamp(wanted, -most, most);
    }

    /// <summary>Dua jendela terdepan berdampingan memenuhi lebar layar, seperti setelah Win+Kiri dan Win+Kanan.</summary>
    /// <param name="windows">Jendela yang tampak di layar ini, yang terdepan lebih dulu.</param>
    public static bool IsSplit(IReadOnlyList<(int Left, int Top, int Width, int Height)> windows, (int Left, int Top, int Width, int Height) area)
    {
        if (windows.Count < 2) return false;
        var (a, b) = windows[0].Left <= windows[1].Left ? (windows[0], windows[1]) : (windows[1], windows[0]);
        return Side(a) && Side(b)
            && Math.Abs(a.Left - area.Left) <= 16 && Math.Abs(b.Left + b.Width - area.Left - area.Width) <= 16
            && Math.Abs(a.Left + a.Width - b.Left) <= 24;

        bool Side((int Left, int Top, int Width, int Height) w) => Math.Abs(w.Top - area.Top) <= 16 && w.Height >= area.Height * 0.45 && w.Width >= area.Width * 0.18 && w.Width <= area.Width * 0.82;
    }
}
