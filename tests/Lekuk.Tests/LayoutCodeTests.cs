using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Docking;
using Lekuk.Core.Widgets;

namespace Lekuk.Tests;

public class LayoutCodeTests
{
    private const string Apps = AppMatch.Folder;
    private static readonly Dictionary<string, string> Installed = new(StringComparer.OrdinalIgnoreCase) { [Apps + "Chrome"] = "Google Chrome", [Apps + "Telegram"] = "Telegram", [Apps + "Milikku"] = "Milikku" };

    private static AppSettings Sample() => new AppSettings
    {
        Accent = "#0A84FF", DockOn = true, DockSize = 60, DockSeeded = true, BarOn = true, Pages = [NotchPage.Home, NotchPage.Timer], Place = new("Bandung", -6.9, 107.6, "Asia/Jakarta"),
        ChatInstructions = "rahasia saya", CaptureFolder = @"D:\Foto pribadi", LyricsOnline = false,
        DockItems = [new(DockKind.Start), new(DockKind.App, "Chrome", Apps + "Chrome"), new(DockKind.App, "Tak ada", Apps + "TidakTerpasang"), new(DockKind.App, "Alat", @"C:\Users\contoh\alat.exe"),
            new(DockKind.Group, "Obrolan") { Items = [new(DockKind.App, "Telegram", Apps + "Telegram")] }, new(DockKind.Separator), new(DockKind.Trash)],
        Shortcuts = [new("Kalkulator", "calc.exe", "\uE8EF"), new("Situs", "https://rahasia.example")],
        Widgets = [new("a", WidgetKind.Note, WidgetSize.Wide, 10, 20) { Note = 42, Folder = @"D:\Foto pribadi", Monitor = @"\\.\DISPLAY2" }],
    }.Normalize();

    private static AppSettings Apply(string text, AppSettings current)
    {
        Assert.Equal(LayoutCodeProblem.None, LayoutCode.Read(text, current, Installed, out var next));
        return next!;
    }

    // Kode dengan isi sesuka hati, seperti yang bisa dibuat orang iseng.
    private static string Forge(string json)
    {
        using var packed = new MemoryStream();
        using (var brotli = new BrotliStream(packed, CompressionLevel.Fastest, true)) brotli.Write(Encoding.UTF8.GetBytes(json));
        byte[] data = packed.ToArray();
        return $"HANZDECK1#{Convert.ToBase64String([.. SHA256.HashData(data)[..4], .. data])}#";
    }

    [Fact]
    public void Setelan_teman_menjadi_sama_dan_data_sendiri_tetap()
    {
        var mine = new AppSettings
        {
            Accent = "#FF9F0A", Fps = 30, TopMargin = 20, Place = new("Medan", 3.6, 98.7, "Asia/Jakarta"), CaptureFolder = @"E:\Saya", DockSeeded = true,
            DockItems = [new(DockKind.App, "Milikku", Apps + "Milikku"), new(DockKind.App, "Chrome", Apps + "Chrome")],
        }.Normalize();
        var next = Apply(LayoutCode.Write(Sample()), mine);
        Assert.Equal(("#0A84FF", 60, true, true), (next.Accent, next.DockSize, next.DockOn, next.BarOn));
        Assert.Equal([NotchPage.Home, NotchPage.Timer], next.Pages);
        Assert.Equal((null, new AppSettings().TopMargin), (next.Fps, next.TopMargin)); // pengirim memakai bawaan
        Assert.Equal(("Medan", @"E:\Saya", true), (next.Place!.Name, next.CaptureFolder, next.LyricsOnline));
        Assert.Equal(["", "Google Chrome", "Obrolan", "Milikku", "", ""], next.DockItems.Select(i => i.Name));
        Assert.Equal(["Telegram"], next.DockItems[2].Items.Select(i => i.Name));
        Assert.Equal((0L, "", ""), (next.Widgets[0].Note, next.Widgets[0].Folder, next.Widgets[0].Monitor));
        Assert.Equal("#FF9F0A", mine.Accent); // yang lama tidak ikut berubah, untuk Urungkan
    }

    [Fact]
    public void Kode_pendek_dan_tahan_dikirim_lewat_obrolan()
    {
        string code = LayoutCode.Write(Sample());
        Assert.InRange(code.Length, 20, 1500);
        Assert.DoesNotContain(code, c => "*_~`".Contains(c)); // tanda tebal dan miring di WhatsApp
        string broken = string.Join("\r\n", code.Chunk(40).Select(c => new string(c) + "\u200B"));
        Assert.Equal(60, Apply($"Nih bro, tempel di HanzDeck ya:\n{broken}\nselamat mencoba #keren", new()).DockSize);
        Assert.Equal(new AppSettings().DockSize, Apply(LayoutCode.Write(new AppSettings().Normalize()), Sample()).DockSize);
    }

    [Fact]
    public void Kode_tidak_memuat_data_pribadi()
    {
        string code = LayoutCode.Write(Sample());
        byte[] data = Convert.FromBase64String(code.Split('#')[1] is var body ? body.PadRight((body.Length + 3) / 4 * 4, '=') : "")[4..];
        using var brotli = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress);
        string json = new StreamReader(brotli).ReadToEnd();
        foreach (string secret in new[] { "Bandung", "rahasia", "Foto pribadi", "contoh", "DISPLAY2", "42", "alat" }) Assert.DoesNotContain(secret, json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Kode_tidak_bisa_menyelipkan_program_perintah_atau_berkas()
    {
        var next = Apply(Forge("""
            { "DockItems": [ { "Kind": "App", "Name": "Chrome", "Target": "powershell.exe", "Arguments": "-c calc" }, { "Kind": "App", "Name": "Chrome", "Target": "\\\\jahat\\bagi\\a.exe" },
                { "Kind": "App", "Name": "Bank", "Target": "shell:AppsFolder\\Chrome", "Arguments": "https://palsu", "Icon": "\\\\jahat\\bagi\\a.ico", "Program": "a.exe", "Id": "x" }, null ],
              "StartPins": [ { "Kind": "App", "Name": "A", "Target": "cmd.exe" } ], "Shortcuts": [ null, { "Name": "File", "Target": "https://palsu" }, { "Name": "Palsu", "Target": "calc.exe", "Glyph": "x" } ],
              "Widgets": [ { "Id": "a", "Kind": "Shortcuts", "Size": "Small", "X": 0, "Y": 0, "Folder": "\\\\jahat\\bagi", "Items": [ { "Name": "A", "Target": "cmd.exe" } ] } ],
              "DockIconFolder": "\\\\jahat\\bagi", "StartImage": "\\\\jahat\\a.png", "StartLogo": "Image", "MusicWebUrl": "https://palsu", "ClipboardEnabled": true, "Theme": "Neon", "DockSize": "besar" }
            """), new AppSettings { DockItems = [], Shortcuts = [], ClipboardEnabled = false });
        Assert.Equal(new DockItem(DockKind.App, "Google Chrome", Apps + "Chrome"), Assert.Single(next.DockItems));
        Assert.Empty(next.StartPins);
        Assert.Equal("Kalkulator", Assert.Single(next.Shortcuts).Name);
        Assert.Empty(Assert.Single(next.Widgets).Items);
        Assert.Equal(("", "", "", "", false, StartLogo.Lekuk), (next.Widgets[0].Folder, next.DockIconFolder, next.StartImage, next.MusicWebUrl, next.ClipboardEnabled, next.StartLogo));
    }

    [Fact]
    public void Kode_yang_salah_dijelaskan_sebabnya()
    {
        string code = LayoutCode.Write(Sample());
        LayoutCodeProblem Try(string? text) { var problem = LayoutCode.Read(text, new(), Installed, out var next); Assert.Equal(problem == LayoutCodeProblem.None, next is not null); return problem; }
        Assert.Equal(LayoutCodeProblem.Missing, Try(null));
        Assert.Equal(LayoutCodeProblem.Missing, Try("halo bro"));
        Assert.Equal(LayoutCodeProblem.Newer, Try(code.Replace("HANZDECK1#", "HANZDECK2#")));
        Assert.Equal(LayoutCodeProblem.Broken, Try(code[..^5]));
        Assert.Equal(LayoutCodeProblem.Broken, Try(code[..30] + (code[30] == 'A' ? 'B' : 'A') + code[31..]));
        Assert.Equal(LayoutCodeProblem.Broken, Try("HANZDECK1##"));
        Assert.Equal(LayoutCodeProblem.Broken, Try(Forge("[]")));
        Assert.Equal(LayoutCodeProblem.Broken, Try(Forge("bukan json")));
        Assert.Equal(LayoutCodeProblem.Broken, Try(Forge("{ \"a\": \"" + new string('x', 1_100_000) + "\" }"))); // mengembang jauh lebih besar dari teksnya
    }

    [Fact]
    public void Widget_dan_sematan_penerima_tidak_hilang_bila_pengirim_tidak_punya()
    {
        var mine = new AppSettings { Widgets = [new("b", WidgetKind.Note, WidgetSize.Small, 0, 0) { Note = 7 }], StartPins = [new(DockKind.App, "Milikku", Apps + "Milikku")] }.Normalize();
        var next = Apply(LayoutCode.Write(new AppSettings().Normalize()), mine);
        Assert.Equal(7, Assert.Single(next.Widgets).Note);
        Assert.Equal("Milikku", Assert.Single(next.StartPins).Name);
    }
}
