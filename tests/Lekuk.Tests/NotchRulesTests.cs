using System.Text.Json;
using Lekuk.Core;

namespace Lekuk.Tests;

public class NotchRulesTests
{
    private static readonly (int, int, int, int) Area = (0, 0, 1920, 1020);

    [Theory]
    [InlineData(FullscreenMode.Hide, true, false, false, false, ClosedLook.Hidden)]
    [InlineData(FullscreenMode.Thin, true, false, false, false, ClosedLook.Thin)]
    [InlineData(FullscreenMode.Thin, true, false, false, true, ClosedLook.Full)]   // mengintip
    [InlineData(FullscreenMode.Keep, true, false, false, false, ClosedLook.Full)]
    [InlineData(FullscreenMode.Hide, true, true, false, false, ClosedLook.Full)]    // peramban dikecualikan
    [InlineData(FullscreenMode.Hide, false, false, true, false, ClosedLook.Thin)]   // layar terbagi
    public void Bentuk_notch_mengikuti_keadaan_layar(FullscreenMode mode, bool full, bool browser, bool split, bool glancing, ClosedLook expected)
    {
        var s = new AppSettings { Fullscreen = mode, FullscreenBrowsers = false, ThinOnSplit = true };
        Assert.Equal(expected, NotchRules.Look(s, new(full, browser, split, glancing)));
    }

    [Fact]
    public void Notch_minimal_melebar_hanya_saat_mengintip()
    {
        var s = new AppSettings { NotchMinimal = true, PeekMinutes = 15, GlanceMinutes = 5 };
        Assert.Equal(ClosedLook.Minimal, NotchRules.Look(s, default));
        Assert.Equal(ClosedLook.Full, NotchRules.Look(s, new(false, false, false, true)));
        Assert.Equal((15, 5, 15), (NotchRules.GlanceEvery(s, ClosedLook.Minimal), NotchRules.GlanceEvery(s, ClosedLook.Thin), NotchRules.GlanceEvery(s, ClosedLook.Full)));
        Assert.Equal(0, NotchRules.GlanceEvery(s, ClosedLook.Hidden)); // yang disembunyikan tidak muncul sendiri
    }

    [Theory]
    [InlineData(0, 1536, 100), InlineData(0, 1920, 115), InlineData(0, 2560, 130), InlineData(0, 3840, 150), InlineData(130, 1536, 130)]
    public void Skala_otomatis_mengikuti_lebar_layar(int chosen, double width, int expected) => Assert.Equal(expected, NotchRules.Scale(chosen, width));

    [Theory]
    [InlineData(8, 1536, 0)]        // hampir di tengah: menempel ke tengah
    [InlineData(200, 1536, 200)]
    [InlineData(-900, 1536, -418)]  // panelnya tetap di layar
    [InlineData(300, 700, 0)]       // layar sempit
    public void Geseran_dibatasi_supaya_panel_tetap_di_layar(double wanted, double width, double expected) => Assert.Equal(expected, NotchRules.Offset(wanted, width, 1));

    [Fact]
    public void Layar_terbagi_dikenali_dari_dua_jendela_terdepan()
    {
        // Bingkai tak terlihat Windows membuat jendela meluber beberapa piksel.
        Assert.True(NotchRules.IsSplit([(953, 0, 974, 1027), (-7, 0, 974, 1027), (0, 0, 1920, 1020)], Area));
        Assert.True(NotchRules.IsSplit([(0, 0, 640, 1020), (640, 0, 1280, 1020)], Area));
        Assert.False(NotchRules.IsSplit([(0, 0, 1920, 1020), (0, 0, 960, 1020)], Area)); // satu dimaksimalkan
        Assert.False(NotchRules.IsSplit([(200, 100, 700, 600), (960, 0, 960, 1020)], Area));
        Assert.False(NotchRules.IsSplit([(0, 0, 960, 1020)], Area));
    }

    [Fact]
    public void Peramban_dikenali_dari_nama_programnya()
    {
        Assert.True(NotchRules.IsBrowser(@"C:\Program Files\Google\Chrome\Application\chrome.exe"));
        Assert.False(NotchRules.IsBrowser(@"C:\Program Files\VideoLAN\VLC\vlc.exe"));
    }

    [Fact]
    public void Pilihan_layar_penuh_versi_lama_ikut_pindah()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("""{ "HideOnFullscreen": false }""")!.Normalize();
        Assert.Equal(FullscreenMode.Keep, old.Fullscreen);
        Assert.DoesNotContain("HideOnFullscreen", JsonSerializer.Serialize(old));
    }
}

public class ClosedHeightTests
{
    [Fact]
    public void Notch_setinggi_bar_atas_di_layar_yang_sama()
    {
        var s = new AppSettings { BarOn = true, BarAllScreens = false, BarHeight = 30, ClosedHeight = 34 };
        Assert.Equal(30, NotchRules.ClosedHeight(s, true, 1.15) * 1.15, 6);
        Assert.Equal(34, NotchRules.ClosedHeight(s, false, 1.15)); // tidak ada bar di layar itu
        s.BarAllScreens = true;
        Assert.Equal(30, NotchRules.ClosedHeight(s, false, 1), 6);
        s.Style = NotchStyle.Floating;
        Assert.Equal(34, NotchRules.ClosedHeight(s, true, 1));
        (s.Style, s.BarOn) = (NotchStyle.Attached, false);
        Assert.Equal(34, NotchRules.ClosedHeight(s, true, 1));
    }
}

public class GlancerTests
{
    [Fact]
    public void Mengintip_beberapa_detik_tiap_selang()
    {
        var (g, t) = (new Glancer(), new DateTime(2026, 12, 24, 10, 0, 0));
        Assert.False(g.Update(t, 15));
        Assert.False(g.Update(t.AddMinutes(14), 15));
        Assert.True(g.Update(t.AddMinutes(15), 15));
        Assert.True(g.Update(t.AddMinutes(15).AddSeconds(5), 15));
        Assert.False(g.Update(t.AddMinutes(15).AddSeconds(7), 15));
        Assert.False(g.Update(t.AddMinutes(29), 15));
        Assert.True(g.Update(t.AddMinutes(30).AddSeconds(8), 15));
        Assert.False(g.Update(t.AddMinutes(30).AddSeconds(9), 0)); // dimatikan di tengah intipan
    }

    [Fact]
    public void Selang_baru_dan_jam_mundur_langsung_dihitung_ulang()
    {
        var (g, t) = (new Glancer(), new DateTime(2026, 12, 24, 10, 0, 0));
        g.Update(t, 60);
        g.Update(t.AddMinutes(1), 5);
        Assert.True(g.Update(t.AddMinutes(6), 5));
        g = new();
        g.Update(t, 30);
        g.Update(t.AddHours(-3), 30);
        Assert.True(g.Update(t.AddHours(-3).AddMinutes(30), 30));
    }
}
