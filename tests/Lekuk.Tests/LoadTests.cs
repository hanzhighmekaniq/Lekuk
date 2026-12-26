using Lekuk.Core;

namespace Lekuk.Tests;

public class LoadTests
{
    private static readonly DateTime Start = new(2026, 12, 26, 20, 0, 0);

    [Fact]
    public void Riwayat_menyimpan_satu_menit_terakhir()
    {
        var past = new LoadHistory();
        for (int i = 0; i <= 90; i++) past.Add(Start.AddSeconds(i), i);
        Assert.Equal(LoadHistory.Seconds + 1, past.Values.Count);
        Assert.Equal((30, 90), (past.Values[0], past.Values[^1]));
    }

    [Fact]
    public void Dua_bacaan_di_detik_yang_sama_hanya_satu_titik()
    {
        var past = new LoadHistory();
        past.Add(Start, 10);
        past.Add(Start.AddSeconds(1), 20);
        past.Add(Start.AddSeconds(1.6), 30);
        Assert.Equal([10, 30], past.Values.OfType<double>());
    }

    [Fact]
    public void Detik_yang_terlewat_disambung_tetapi_waktu_tidur_tidak()
    {
        var past = new LoadHistory();
        past.Add(Start, 10);
        past.Add(Start.AddSeconds(2), 20);
        Assert.Equal([10, 20, 20], past.Values.OfType<double>());
        past.Add(Start.AddSeconds(22), 30);
        Assert.Null(past.Values[^2]);
        Assert.Equal([10, 20, 20, 30], past.Values.OfType<double>());
        past.Add(Start.AddHours(2), 40);
        Assert.Equal([40], past.Values.OfType<double>());
        past.Add(Start, 50); // jam komputer dimundurkan
        Assert.Equal([50], past.Values.OfType<double>());
    }

    [Fact]
    public void Proses_satu_aplikasi_dijumlahkan_dan_bagian_windows_menjadi_satu()
    {
        var apps = AppUse.Group(
        [
            new("chrome.exe", @"C:\Chrome\chrome.exe", 4, 300, 1), new("chrome.exe", @"c:\chrome\CHROME.exe", 6, 200, 2),
            new("svchost.exe", @"C:\Windows\System32\svchost.exe", 1, 50, 0), new("System", "", 2, 10, 0), new("MsMpEng.exe", "", 3, 90, 0),
        ]);
        Assert.Equal(new AppUse("chrome", @"C:\Chrome\chrome.exe", 10, 500, 3), apps.Single(a => a.Name == "chrome"));
        Assert.Equal(new AppUse(AppUse.Windows, "", 3, 60, 0), apps.Single(a => a.Name == AppUse.Windows));
        Assert.Equal("Microsoft Defender", apps.Single(a => a.Cpu == 3 && a.Memory == 90).Name);
    }

    [Fact]
    public void Urutan_menurut_yang_ditanyakan()
    {
        AppUse a = new("A", "a", 40, 100_000_000, 0), b = new("B", "b", 5, 900_000_000, 60), c = new("C", "c", 0.1, 20_000_000, 0);
        Assert.Equal([a, b], AppUse.Top([c, b, a], AppRank.Cpu, 5));
        Assert.Equal([b, a, c], AppUse.Top([c, b, a], AppRank.Memory, 5));
        Assert.Equal([b], AppUse.Top([c, b, a], AppRank.Gpu, 5));
        Assert.Equal([b], AppUse.Top([c, b, a], AppRank.Heat, 1));
    }

    [Fact]
    public void Baris_tidak_berpindah_selama_mouse_di_atasnya()
    {
        AppUse a = new("A", "a", 1, 0, 0), b = new("B", "b", 9, 0, 0);
        Assert.Equal(["A", null], AppUse.Arrange(["a", "hilang"], [a, b], AppRank.Cpu, 5, hold: true).Select(x => x?.Name));
        Assert.Equal(["B", "A"], AppUse.Arrange(["a", "hilang"], [a, b], AppRank.Cpu, 5, hold: false).Select(x => x?.Name));
    }

    [Theory]
    [InlineData(68, Heat.Normal), InlineData(80, Heat.Warm), InlineData(94, Heat.Warm), InlineData(95, Heat.Hot)]
    public void Tingkat_panas(int temperature, Heat expected) => Assert.Equal(expected, HardwareState.HeatOf(temperature));
}
