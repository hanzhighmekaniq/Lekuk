using System.IO.Compression;
using System.Text;
using Lekuk.Core;
using Lekuk.Core.Desk;

namespace Lekuk.Tests;

public sealed class ScriptTests
{
    private static MemoryStream Bytes(string text, Encoding? encoding = null) => new((encoding ?? new UTF8Encoding(false)).GetBytes(text));

    private static MemoryStream Word(string body)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
            writer.Write($"<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{body}</w:body></w:document>");
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void Text_files_lose_only_messy_line_breaks() =>
        Assert.Equal("Selamat pagi\n\nTeman-teman", ScriptReader.Read("a.TXT", Bytes("\uFEFFSelamat pagi  \r\n\r\n\r\n\r\nTeman-teman\r\n")));

    [Fact]
    public void Text_encodings_are_guessed()
    {
        Assert.Equal("Café é", ScriptReader.Read("a.txt", Bytes("Café é", Encoding.Latin1)));
        Assert.Equal("سلام 你好", ScriptReader.Read("a.txt", Bytes("سلام 你好")));
        foreach (var encoding in new Encoding[] { Encoding.Unicode, Encoding.BigEndianUnicode })
            Assert.Equal("Halo", ScriptReader.Read("a.txt", new MemoryStream([.. encoding.GetPreamble(), .. encoding.GetBytes("Halo")])));
    }

    [Fact]
    public void Word_documents_give_their_visible_text()
    {
        string text = ScriptReader.Read("pidato.docx", Word("""
            <w:p><w:r><w:t>Yang terhormat </w:t></w:r><w:r><w:t xml:space="preserve">Bapak &amp; Ibu</w:t></w:r></w:p>
            <w:p/>
            <w:p><w:del><w:r><w:delText>dihapus</w:delText></w:r></w:del><w:r><w:t>Baris</w:t><w:tab/><w:t>satu</w:t><w:br/><w:t>dua</w:t></w:r></w:p>
            """));
        Assert.Equal("Yang terhormat Bapak & Ibu\n\nBaris satu\ndua", text);
    }

    [Theory]
    [InlineData("lama.doc", ScriptProblem.OldWord)]
    [InlineData("foto.png", ScriptProblem.Unknown)]
    [InlineData("rusak.docx", ScriptProblem.Broken)]
    [InlineData("kosong.txt", ScriptProblem.Empty)]
    public void Problems_are_named(string file, ScriptProblem problem) =>
        Assert.Equal(problem, Assert.Throws<ScriptException>(() => ScriptReader.Read(file, Bytes(file.StartsWith("kosong") ? " \n " : "bukan zip"))).Problem);

    [Fact]
    public void Reading_time_follows_the_word_count()
    {
        string text = string.Join(' ', Enumerable.Repeat("kata-kata", 260)) + " — …";
        Assert.Equal(260, ScriptReader.Words(text));
        Assert.Equal(TimeSpan.FromMinutes(2), ScriptReader.Length(text, 130));
    }
}

public sealed class PreviewTests
{
    [Theory]
    [InlineData(@"C:\a\Foto.JPG", PreviewKind.Image)]
    [InlineData("a.pdf", PreviewKind.Pdf)]
    [InlineData("a.docx", PreviewKind.Document)]
    [InlineData("lagu.mp3", PreviewKind.Media)]
    [InlineData("kode.cs", PreviewKind.Text)]
    [InlineData("arsip.zip", PreviewKind.Archive)]
    [InlineData("program.exe", PreviewKind.Other)]
    [InlineData("LICENSE", PreviewKind.Other)]
    public void Kind_follows_the_extension(string path, PreviewKind kind) => Assert.Equal(kind, Previews.Kind(path));

    [Fact]
    public void Unknown_files_are_text_only_without_binary_bytes()
    {
        Assert.True(TextFile.LooksText("MIT License\r\n"u8));
        Assert.True(TextFile.LooksText([0xFF, 0xFE, 65, 0]));
        Assert.False(TextFile.LooksText([0x4D, 0x5A, 0x90, 0, 3]));
        Assert.False(TextFile.LooksText([]));
        Assert.Equal("aé", TextFile.Decode([97, 0xC3, 0xA9, 0xC3], partial: true)); // terpotong di tengah huruf
        Assert.Equal("Café", TextFile.Decode([67, 97, 102, 0xE9]));
    }

    [Theory]
    [InlineData(0, "0 byte")]
    [InlineData(1536, "1,5 KB")]
    [InlineData(734_003_200, "700 MB")]
    public void Sizes_are_short(long bytes, string text)
    {
        L.Use(AppLanguage.Indonesian, null!);
        Assert.Equal(text, Previews.Size(bytes));
    }

    [Fact]
    public void Standby_waits_for_a_truly_idle_screen()
    {
        var idle = TimeSpan.FromMinutes(10);
        Assert.True(StandbyRule.IsDue(10, idle, false, false, false));
        Assert.False(StandbyRule.IsDue(0, idle, false, false, false));
        Assert.False(StandbyRule.IsDue(15, idle, false, false, false));
        Assert.False(StandbyRule.IsDue(10, idle, true, false, false));
        Assert.False(StandbyRule.IsDue(10, idle, false, true, false));
        Assert.False(StandbyRule.IsDue(10, idle, false, false, true));
    }
}

public sealed class ColorNameTests
{
    [Theory]
    [InlineData(255, 0, 0, "Merah")]
    [InlineData(0, 128, 0, "Hijau")]
    [InlineData(0, 0, 255, "Biru")]
    [InlineData(255, 255, 0, "Kuning")]
    [InlineData(255, 165, 0, "Jingga")]
    [InlineData(128, 0, 128, "Ungu")]
    [InlineData(255, 192, 203, "Merah muda")]
    [InlineData(128, 128, 128, "Abu-abu")]
    [InlineData(250, 250, 250, "Putih")]
    [InlineData(18, 18, 18, "Hitam")]
    [InlineData(139, 69, 19, "Cokelat")]
    [InlineData(0, 0, 90, "Biru dongker")]
    [InlineData(64, 224, 208, "Toska")]
    [InlineData(150, 30, 25, "Merah")] // benda merah di tempat redup
    public void Everyday_colors_get_everyday_names(byte r, byte g, byte b, string name) => Assert.StartsWith(name, ColorNames.Find(r, g, b));

    [Fact]
    public void Lab_round_trips()
    {
        var (r, g, b) = Lab.From("#C8446A").ToLinear();
        Assert.Equal(0.5776, r, 3);
        Assert.Equal(0.0578, g, 3);
        Assert.Equal(0.1441, b, 3);
    }
}

public sealed class WallpaperTests
{
    [Fact]
    public void Palettes_go_from_dark_to_light()
    {
        foreach (var palette in WallpaperPalette.All)
        {
            var light = palette.Colors.Select(c => Lab.From(c).L).ToList();
            Assert.Equal(light.Order(), light);
        }
    }

    [Fact]
    public void Rotation_changes_only_with_the_period()
    {
        var t = new DateTime(2026, 12, 24, 9, 10, 0);
        string hour = WallpaperPlan.Period(t, WallpaperRotation.Hourly);
        Assert.Equal(hour, WallpaperPlan.Period(t.AddMinutes(40), WallpaperRotation.Hourly));
        Assert.NotEqual(hour, WallpaperPlan.Period(t.AddMinutes(55), WallpaperRotation.Hourly));
        Assert.Equal(WallpaperPlan.Recipe(WallpaperKind.Gradient, -1, 5, 10, hour), WallpaperPlan.Recipe(WallpaperKind.Gradient, -1, 5, 10, hour));
        var recipes = Enumerable.Range(0, 24).Select(i => WallpaperPlan.Recipe(WallpaperKind.Gradient, -1, 5, 10, $"{i}")).ToList();
        Assert.True(recipes.Select(r => r.Palette).Distinct().Count() > 4);
        Assert.All(recipes, r => Assert.InRange(r.Palette, 0, WallpaperPalette.All.Length - 1));
        Assert.Equal(new(WallpaperKind.Abstract, 3, 77, 0), WallpaperPlan.Recipe(WallpaperKind.Abstract, 3, 77, 0, ""));
    }

    [Fact]
    public void Photos_take_turns()
    {
        var t = new DateTime(2026, 12, 24, 9, 0, 0);
        string[] files = ["c.jpg", "A.jpg", "b.jpg"];
        var shown = Enumerable.Range(0, 3).Select(i => WallpaperPlan.Photo(files, t.AddDays(i), WallpaperRotation.Daily)).ToList();
        Assert.Equal(3, shown.Distinct().Count());
        Assert.Equal("A.jpg", WallpaperPlan.Photo(files, t, WallpaperRotation.Off));
        Assert.Null(WallpaperPlan.Photo([], t, WallpaperRotation.Daily));
    }

    [Theory]
    [InlineData(WallpaperKind.Gradient, 1)]
    [InlineData(WallpaperKind.Abstract, 1)]
    [InlineData(WallpaperKind.Abstract, 2)]
    [InlineData(WallpaperKind.Abstract, 3)]
    [InlineData(WallpaperKind.Abstract, 4)]
    [InlineData(WallpaperKind.Abstract, 5)]
    public void Paintings_are_opaque_repeatable_and_varied(WallpaperKind kind, int seed)
    {
        const int width = 160, height = 100;
        var recipe = new WallpaperRecipe(kind, 0, seed, 0);
        var pixels = WallpaperPainter.Paint(recipe, width, height);
        Assert.Equal(width * height * 4, pixels.Length);
        Assert.Equal(pixels, WallpaperPainter.Paint(recipe, width, height));
        Assert.NotEqual(pixels, WallpaperPainter.Paint(recipe with { Seed = seed + 50 }, width, height));
        Assert.All(pixels.Where((_, i) => i % 4 == 3), a => Assert.Equal(255, a));
        Assert.True(pixels.Where((_, i) => i % 4 == 2).Select(v => v / 16).Distinct().Count() >= 5, "terlalu polos");
    }

    [Fact]
    public void Grain_adds_visible_noise()
    {
        double Rough(int grain)
        {
            var p = WallpaperPainter.Paint(new(WallpaperKind.Gradient, 5, 3, grain), 200, 120);
            return Enumerable.Range(0, 200 * 120 - 1).Average(i => Math.Abs(p[i * 4 + 1] - p[i * 4 + 5]));
        }
        Assert.InRange(Rough(0), 0, 1.5);
        Assert.InRange(Rough(50), 5, 14);
    }

    [Fact]
    public void Solid_images_tile_seamlessly_and_logos_keep_the_background()
    {
        byte[] ground = [.. Enumerable.Repeat(new byte[] { 9, 9, 9, 255 }, 8 * 4).SelectMany(p => p)];
        byte[] solid = [1, 1, 1, 255, 2, 2, 2, 255];
        var copy = (byte[])ground.Clone();
        WallpaperPainter.AddPattern(copy, 8, solid, 2, 1);
        Assert.Equal([1, 2, 2, 1, 1, 2, 2, 1], Enumerable.Range(0, 8).Select(x => (int)copy[x * 4]));
        copy = (byte[])ground.Clone();
        WallpaperPainter.AddPattern(copy, 8, [0, 0, 0, 0, 50, 50, 50, 255], 2, 1);
        Assert.Equal([9, 50, 9, 9, 50], Enumerable.Range(0, 5).Select(x => (int)copy[x * 4]));
    }
}

public class BlurTests
{
    [Fact]
    public void Buram_meratakan_tanpa_mengubah_warna_rata()
    {
        const int size = 32;
        var flat = Enumerable.Range(0, size * size * 4).Select(i => new byte[] { 40, 90, 160, 255 }[i % 4]).ToArray();
        var copy = flat.ToArray();
        Lekuk.Core.Desk.Blur.Soften(flat, size, size, 5, 1);
        Assert.Equal(copy, flat);

        var half = new byte[size * size * 4];
        for (int y = 0; y < size; y++) for (int x = size / 2; x < size; x++) for (int c = 0; c < 3; c++) half[(y * size + x) * 4 + c] = 200;
        Lekuk.Core.Desk.Blur.Soften(half, size, size, 3);
        int At(int x) => half[(10 * size + x) * 4];
        Assert.InRange(At(size / 2), 80, 125);
        Assert.Equal((0, 200), (At(0), At(size - 1)));
        Assert.True(Enumerable.Range(1, size - 1).All(x => At(x) >= At(x - 1)));
    }
}

public class AlphaTests
{
    [Fact]
    public void Warna_yang_belum_dikalikan_diperbaiki_sekali_saja()
    {
        byte[] straight = [200, 100, 50, 128, 10, 20, 30, 255, 90, 90, 90, 0];
        Assert.True(Lekuk.Core.Desk.Alpha.Premultiply(straight));
        Assert.Equal([100, 50, 25, 128, 10, 20, 30, 255, 0, 0, 0, 0], straight);
        Assert.False(Lekuk.Core.Desk.Alpha.Premultiply(straight));
    }

    [Fact]
    public void Gambar_yang_sudah_benar_tidak_disentuh()
    {
        byte[] fine = [128, 64, 0, 128, 255, 255, 255, 255];
        Assert.False(Lekuk.Core.Desk.Alpha.Premultiply(fine));
        Assert.Equal([128, 64, 0, 128, 255, 255, 255, 255], fine);
    }
}
