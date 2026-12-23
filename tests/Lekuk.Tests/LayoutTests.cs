using System.Text.Json;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Docking;
using Lekuk.Core.Widgets;

namespace Lekuk.Tests;

public class LayoutTests
{
    private const string Profile = @"C:\Users\contoh";

    private static AppSettings Sample() => new AppSettings
    {
        Accent = "#0A84FF", DockSize = 60, DockSeeded = true, Pages = [NotchPage.Home, NotchPage.Timer],
        Place = new("Bandung", -6.9, 107.6, "Asia/Jakarta"), ChatInstructions = "rahasia saya", CaptureFolder = @"D:\Foto pribadi", MusicWebUrl = "https://musik.rumah.example",
        DockItems = [new(DockKind.App, "Alat", @"C:\Users\contoh\AppData\Local\Alat\alat.exe"), new(DockKind.App, "Hilang", @"C:\Tidak\ada.exe"), new(DockKind.App, "Notepad", @"shell:AppsFolder\Notepad"),
            new(DockKind.Group, "Grup") { Items = [new(DockKind.App, "Dalam", @"C:\Users\contoh\dalam.exe"), new(DockKind.App, "Hilang juga", @"C:\Tidak\ada2.exe")] }],
        Widgets = [new("a", WidgetKind.Note, WidgetSize.Wide, 10, 20) { Note = 42, Monitor = @"\\.\DISPLAY2" }],
    }.Normalize();

    [Fact]
    public void Ekspor_tidak_memuat_data_pribadi()
    {
        string json = LayoutFile.Write(Sample(), Profile);
        foreach (string secret in new[] { "Bandung", "rahasia", "Foto pribadi", "musik.rumah", "contoh", "DISPLAY2", "42" }) Assert.DoesNotContain(secret, json);
        Assert.Contains("%USERPROFILE%", json);
    }

    [Fact]
    public void Semua_nama_pribadi_memang_ada_di_pengaturan() => Assert.All(LayoutFile.Personal, name => Assert.NotNull(typeof(AppSettings).GetProperty(name)));

    [Fact]
    public void Impor_mengganti_tampilan_dan_mempertahankan_data_sendiri()
    {
        var mine = new AppSettings { Place = new("Medan", 3.6, 98.7, "Asia/Jakarta"), CaptureFolder = @"E:\Saya", Accent = "#FF9F0A" };
        var next = LayoutFile.Read(LayoutFile.Write(Sample(), Profile), mine, @"C:\Users\lain", path => !path.Contains("Tidak"))!;
        Assert.Equal(("#0A84FF", 60, "Medan", @"E:\Saya"), (next.Accent, next.DockSize, next.Place!.Name, next.CaptureFolder));
        Assert.Equal([NotchPage.Home, NotchPage.Timer], next.Pages);
        Assert.Equal(["Alat", "Notepad", "Grup"], next.DockItems.Select(i => i.Name));
        Assert.Equal(@"C:\Users\lain\AppData\Local\Alat\alat.exe", next.DockItems[0].Target);
        Assert.Equal(["Dalam"], next.DockItems[2].Items.Select(i => i.Name));
        Assert.Equal((0L, ""), (next.Widgets[0].Note, next.Widgets[0].Monitor));
        Assert.Equal("#FF9F0A", mine.Accent); // yang lama tidak ikut berubah, untuk Urungkan
    }

    [Theory]
    [InlineData("bukan json")]
    [InlineData("""{ "a": 1 }""")]
    [InlineData("[]")]
    [InlineData("""{ "lekuk": 1 }""")]
    public void Berkas_lain_ditolak(string json) => Assert.Null(LayoutFile.Read(json, new(), Profile, _ => true));

    [Fact]
    public void Pilihan_yang_belum_dikenal_dilewati()
    {
        var next = LayoutFile.Read("""{ "lekuk": 9, "pengaturan": { "Theme": "Neon", "Baru": true, "DockSize": "besar", "ClosedHeight": 40, "Shortcuts": [null], "DockItems": [null, { "Kind": "App", "Target": null }] } }""", new() { DockSize = 50 }, Profile, _ => true)!;
        Assert.Equal((NotchTheme.Dark, 50, 40), (next.Theme, next.DockSize, next.ClosedHeight));
        Assert.Empty(next.DockItems);
    }

    [Fact]
    public void Susunan_tidak_menyentuh_data_dan_tidak_bergantung_urutan()
    {
        foreach (var preset in SettingsPreset.All)
        {
            var direct = Sample();
            preset.Apply(direct);
            Assert.Equal(("Bandung", 4, 1), (direct.Place!.Name, direct.DockItems.Length, direct.Widgets.Length));
            var after = Sample();
            foreach (var other in SettingsPreset.All.Where(p => p.Name is "Minimalis" or "PC ringan")) other.Apply(after);
            preset.Apply(after);
            // Dock dan Stage Manager memang dibiarkan oleh susunan yang tidak menyebutnya.
            Assert.Equal((direct.NotchMinimal, direct.Fps, direct.NavOnHover, direct.LeftSlot, direct.CenterSlot, direct.RightSlot, direct.Ring, direct.AlertStyle), (after.NotchMinimal, after.Fps, after.NavOnHover, after.LeftSlot, after.CenterSlot, after.RightSlot, after.Ring, after.AlertStyle));
            string once = JsonSerializer.Serialize(direct);
            preset.Apply(direct);
            Assert.Equal(once, JsonSerializer.Serialize(direct));
        }
    }
}
