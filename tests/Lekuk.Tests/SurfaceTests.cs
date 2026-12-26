using Lekuk.Core;

namespace Lekuk.Tests;

public class SurfaceTests
{
    [Fact]
    public void Teks_selalu_terbaca_di_atas_warna_apa_pun()
    {
        var random = new Random(7);
        foreach (var fill in Enum.GetValues<SurfaceFill>())
            for (int i = 0; i < 400; i++)
            {
                string Color() => new Rgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)).ToString();
                var s = new AppSettings { Theme = NotchTheme.Custom, SurfaceFill = fill, SurfaceColor = Color(), SurfaceColor2 = Color(), Accent = AppSettings.AccentChoices[i % 5] };
                var tone = SurfaceTone.From(s, false);
                foreach (var surface in new[] { tone.Top, tone.Bottom, tone.Top.Mix(tone.Bottom, 0.5) })
                {
                    Assert.True(tone.Text.Contrast(surface) >= 7, $"{fill} {s.SurfaceColor} {s.SurfaceColor2}: teks {tone.Text.Contrast(surface):N1}");
                    Assert.True(tone.TextFaint.Contrast(surface) >= 4.5, $"{fill} {s.SurfaceColor} {s.SurfaceColor2}: samar {tone.TextFaint.Contrast(surface):N1}");
                }
            }
    }

    [Theory]
    [InlineData(SurfaceFill.Plain, false), InlineData(SurfaceFill.Soft, false), InlineData(SurfaceFill.Soft, true), InlineData(SurfaceFill.Full, false)]
    public void Tema_bawaan_dengan_gradien_tetap_terbaca(SurfaceFill fill, bool light)
    {
        foreach (string accent in AppSettings.AccentChoices)
        {
            var tone = SurfaceTone.From(new AppSettings { SurfaceFill = fill, Accent = accent }, light);
            Assert.Equal(light, tone.IsLight);
            Assert.True(tone.TextFaint.Contrast(tone.Bottom) >= 4.5 && tone.Text.Contrast(tone.Bottom) >= 7);
        }
    }

    [Fact]
    public void Tema_polos_memakai_warna_tetap()
    {
        var tone = SurfaceTone.From(new(), false);
        Assert.Equal(("#000000", "#F5F5F7", "#8E8E96"), (tone.Top.ToString(), tone.Text.ToString(), tone.TextFaint.ToString()));
    }

    [Fact]
    public void Warna_terang_memakai_teks_gelap()
    {
        Assert.True(SurfaceTone.From(new() { Theme = NotchTheme.Custom, SurfaceColor = "#FFE9C9" }, false).IsLight);
        Assert.False(SurfaceTone.From(new() { Theme = NotchTheme.Custom, SurfaceColor = "#16213A" }, true).IsLight);
    }
}
