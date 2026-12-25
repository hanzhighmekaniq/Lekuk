using Lekuk.Core;
using Lekuk.Core.Docking;

namespace Lekuk.Tests;

public class DockTests
{
    private static readonly double[] Ten = [.. Enumerable.Repeat(40.0, 10)];

    [Fact]
    public void Tanpa_pembesaran_ikon_berjajar_dengan_jarak_tetap()
    {
        var slots = DockMath.Layout(Ten, 40, 6, 100, 1, 1);
        Assert.Equal([0, 46, 92, 138, 184, 230, 276, 322, 368, 414], slots.Select(s => s.Left));
        Assert.All(slots, s => Assert.Equal(1, s.Scale));
    }

    [Theory]
    [InlineData(20), InlineData(42), InlineData(150), InlineData(230.5), InlineData(400), InlineData(453)]
    public void Titik_di_bawah_mouse_tidak_bergeser(double mouse)
    {
        var plain = DockMath.Layout(Ten, 40, 6, mouse, 1, 1);
        var large = DockMath.Layout(Ten, 40, 6, mouse, 1.8, 1);
        int under = DockMath.Hit(plain, mouse, 6);
        double share = Math.Clamp((mouse - plain[under].Left) / 40, 0, 1);
        double after = large[under].Left + share * large[under].Width + (mouse - plain[under].Left - share * 40);
        Assert.Equal(mouse, after, 6);
        Assert.Equal(under, DockMath.Hit(large, mouse, 6));
    }

    [Theory]
    [InlineData(DockPlace.Left), InlineData(DockPlace.Right)]
    public void Dock_di_tepi_melebar_ke_satu_arah_dan_ikon_di_bawah_mouse_tetap_yang_terbesar(DockPlace place)
    {
        foreach (double x in new[] { 25.0, 130, 300, 420 })
        {
            var slots = DockMath.Layout(Ten, 40, 6, x, 1.8, 1, place);
            if (place == DockPlace.Left) Assert.Equal(0, slots[0].Left, 6); else Assert.Equal(454, slots[^1].Left + slots[^1].Width, 6);
            var under = slots[DockMath.Hit(slots, x, 6)];
            Assert.True(slots.Max(s => s.Scale) - under.Scale < 0.02);
        }
    }

    [Fact]
    public void Ikon_terdekat_paling_besar_dan_tidak_ada_yang_bertumpuk()
    {
        var slots = DockMath.Layout(Ten, 40, 6, 46 * 4 + 20, 1.6, 1);
        Assert.Equal(4, Array.IndexOf(slots, slots.MaxBy(s => s.Scale)));
        Assert.Equal(1.6, slots[4].Scale, 6);
        Assert.Equal(1, slots[0].Scale);
        for (int i = 1; i < slots.Length; i++) Assert.Equal(6, slots[i].Left - slots[i - 1].Left - slots[i - 1].Width, 6);
        Assert.True(slots.Sum(s => s.Width) - 400 <= DockMath.MostExtra(Ten, 40, 6, 1.6) + 1e-9);
    }

    [Fact]
    public void Peralihan_masuk_dan_keluar_mulus_dari_nol()
    {
        Assert.Equal(DockMath.Layout(Ten, 40, 6, 200, 1, 1), DockMath.Layout(Ten, 40, 6, 200, 1.6, 0));
        double half = DockMath.Layout(Ten, 40, 6, 204, 1.6, 0.5).Max(s => s.Scale);
        Assert.Equal(1.3, half, 6);
    }

    [Fact]
    public void Celah_milik_ikon_terdekat_dan_di_luar_tidak_mengenai_apa_pun()
    {
        var slots = DockMath.Layout(Ten, 40, 6, 0, 1, 1);
        Assert.Equal([0, 1, 9, -1, -1], new[] { 42.0, 44, 455, 460, -10 }.Select(x => DockMath.Hit(slots, x, 6)));
        Assert.Equal([0, 1, 10], new[] { 10.0, 30, 900 }.Select(x => DockMath.DropIndex(Ten, 6, x)));
    }

    [Fact]
    public void Isi_rusak_dan_pemisah_berlebih_dibuang()
    {
        DockItem[] items =
        [
            new(DockKind.Separator), new(DockKind.App, "Tanpa tujuan"), new(DockKind.Start), new(DockKind.Start), new(DockKind.App, "A", "a.exe"), null!, new(DockKind.Separator), new(DockKind.Separator),
            new(DockKind.Group, "G") { Items = [new(DockKind.App, "B", "b.exe"), new(DockKind.Trash), new(DockKind.App)] }, new(DockKind.Separator),
        ];
        var clean = DockItem.Clean(items);
        Assert.Equal([DockKind.Start, DockKind.App, DockKind.Separator, DockKind.Group], clean.Select(i => i.Kind));
        Assert.Equal("b.exe", Assert.Single(clean[3].Items).Target);
        Assert.Equal(clean, DockItem.Clean(clean));
        Assert.Empty(DockItem.Clean(null));
    }

    [Fact]
    public void Susunan_siap_pakai_tidak_membuang_aplikasi_pengguna()
    {
        DockItem[] mine = [new(DockKind.Start), new(DockKind.App, "A", "a.exe"), new(DockKind.Group, "G") { Items = [new(DockKind.App, "B", "b.exe")] }, new(DockKind.Separator), new(DockKind.Trash)];
        foreach (var preset in DockPreset.All)
        {
            var next = preset.Apply(mine);
            Assert.Equal(["A", "G"], next.Where(i => i.Kind is DockKind.App or DockKind.Group).Select(i => i.Name));
            Assert.Equal(preset.Extras.Order(), next.Where(i => DockItem.IsSingle(i.Kind)).Select(i => i.Kind).Order());
            Assert.Equal(next, preset.Apply(next));
        }
    }

    private static readonly AppMatch Match = new(
    [
        new("Google Chrome", @"shell:AppsFolder\Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
        new("YouTube", @"shell:AppsFolder\Chrome._crx_agimnk", @"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe"),
        new("Kalkulator", @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
        new("Penyunting (mode aman)", @"shell:AppsFolder\Editor.Safe", @"C:\Editor\editor.exe"), new("Penyunting", @"shell:AppsFolder\Editor", @"C:\Editor\editor.exe"),
        new("Obrolan", @"shell:AppsFolder\com.squirrel.Obrolan.Obrolan", @"C:\Users\U\AppData\Local\Obrolan\Update.exe"),
        new("Alat baris perintah", @"shell:AppsFolder\Alat", @"C:\Windows\System32\cmd.exe"), new("File Explorer", @"shell:AppsFolder\Microsoft.Windows.Explorer"),
        new("Kit", @"shell:AppsFolder\Microsoft.AutoGenerated.{1}", @"C:\WINDOWS\explorer.exe"), // pintasan ke sebuah folder
    ]);

    [Theory]
    [InlineData("Chrome", "", "Google Chrome")]
    [InlineData("Chrome.UserData.Profile1", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google Chrome")]
    [InlineData("Chrome._crx_agimnk", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "YouTube")]
    [InlineData("microsoft.windowscalculator_8wekyb3d8bbwe!App", "", "Kalkulator")]
    [InlineData("", @"c:\editor\EDITOR.exe", "Penyunting")]
    [InlineData("", @"C:\Users\U\AppData\Local\Obrolan\app-1.0.9275\Obrolan.exe", "Obrolan")]
    [InlineData("", @"C:\Windows\System32\cmd.exe", "Cmd")]
    [InlineData("", @"C:\Windows\explorer.exe", "File Explorer")]
    [InlineData("", @"D:\Permainan\seru.exe", "Seru")]
    public void Jendela_dikenali_sebagai_aplikasinya(string id, string path, string name) => Assert.Equal(name, Match.Find(id, path).Name);

    [Fact]
    public void Ikon_tersemat_mewakili_jendela_yang_benar()
    {
        var chrome = Match.Find("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe");
        Assert.True(Match.Is(new(DockKind.App, "Chrome", @"shell:AppsFolder\chrome"), chrome));
        Assert.True(Match.Is(new(DockKind.App, "Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"), chrome));
        Assert.False(Match.Is(new(DockKind.App, "Kerja", @"C:\Program Files\Google\Chrome\Application\chrome.exe") { Arguments = "--profile-directory=\"Profile 1\"" }, chrome));
        var unknown = Match.Find("Chrome._crx_lain", @"C:\Program Files\Google\Chrome\Application\chrome.exe");
        Assert.False(Match.Is(new(DockKind.App, "Chrome", @"shell:AppsFolder\Chrome"), unknown));
        Assert.False(Match.Is(new(DockKind.Trash), chrome));
    }

    [Fact]
    public void Aplikasi_yang_memperbarui_diri_tetap_satu_ikon()
    {
        const string telegram = @"C:\Users\U\AppData\Roaming\Telegram Desktop\Telegram.exe", discord = @"C:\Users\U\AppData\Local\Discord\";
        var match = new AppMatch([new("Telegram", @"shell:AppsFolder\Telegram.TelegramDesktop", telegram), new("Discord", @"shell:AppsFolder\com.squirrel.Discord.Discord", discord + "Discord.exe")]);
        var pinned = new DockItem(DockKind.App, "Telegram", @"shell:AppsFolder\Telegram.TelegramDesktop");
        foreach (string path in new[] { telegram, telegram + ".old", telegram + ".OLD", telegram + "~" }) Assert.True(match.Is(pinned, match.Find("", path)));

        var running = match.Find("", discord + @"app-1.0.9275\Discord.exe");
        Assert.Equal("Discord", running.Name);
        Assert.True(match.Is(new(DockKind.App, "Discord", @"shell:AppsFolder\com.squirrel.Discord.Discord"), running));
        Assert.True(match.Is(new(DockKind.App, "Discord", discord + @"app-1.0.9001\Discord.exe"), running)); // disematkan dari versi sebelumnya
        Assert.False(match.Is(pinned, running));

        // Tanpa pintasan di Menu Mulai, nama dan alamatnya tetap yang bisa dibuka lagi.
        var unlisted = match.Find("", @"D:\Alat\alat.exe.old");
        Assert.Equal(("Alat", @"D:\Alat\alat.exe", @"D:\Alat\alat.exe"), (unlisted.Name, unlisted.Target, unlisted.Path));
        Assert.True(match.Is(new(DockKind.App, "Lain", @"D:\Lain\app-1.0\lain.exe"), match.Find("", @"D:\Lain\app-1.1\lain.exe")));
        Assert.Equal("Seru.exemplar", match.Find("", @"D:\seru.exemplar.exe").Name);
    }

    [Fact]
    public void Profil_peramban_dibaca_dari_berkasnya()
    {
        var found = BrowserProfiles.Read("""{"profile":{"info_cache":{"Profile 2":{"name":"Kerja"},"Default":{"name":"Budi"},"Profile 3":{}}}}""");
        Assert.Equal([("Budi", "Default"), ("Kerja", "Profile 2"), ("Profile 3", "Profile 3")], found.Select(p => (p.Name, p.Argument.Split('"')[1])));
        Assert.Equal("--profile-directory=\"Profile 2\"", found[1].Argument);
        Assert.Empty(BrowserProfiles.Read("rusak"));
        Assert.Empty(BrowserProfiles.Read("{}"));
    }

    [Fact]
    public void Profil_firefox_dibaca_tanpa_profil_kosong_bawaannya()
    {
        const string install = "[Install308046B0AF4A39CB]\r\nDefault=Profiles/x.default-release\r\nLocked=1\r\n\r\n";
        var found = BrowserProfiles.Read(install + "[Profile1]\r\nName=default\r\nIsRelative=1\r\n\r\n[Profile0]\r\nName=default-release\r\n\r\n[Profile2]\r\nName=Kerja kantor\r\n\r\n[General]\r\nName=bukan profil\r\n");
        Assert.Equal([("default-release", "-P \"default-release\""), ("Kerja kantor", "-P \"Kerja kantor\"")], found.Select(p => (p.Name, p.Argument)));
        Assert.Equal("default", Assert.Single(BrowserProfiles.Read("[Profile0]\nName=default\n")).Name);
        Assert.Empty(BrowserProfiles.Read("[Profile0]\nName=ada \" kutip\n")); // tidak bisa ditulis dengan aman di baris perintah
    }

    [Fact]
    public void Pintasan_dengan_perintah_tambahan_bukan_aplikasi_polosnya()
    {
        const string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        Assert.Equal(@"shell:AppsFolder\Chrome", Match.Pin("Chrome", @"C:\p\Chrome.lnk", "", chrome).Target);
        var work = Match.Pin("Kerja", @"C:\p\Kerja.lnk", "Chrome.UserData.Profile1", chrome, "--profile-directory=\"Profile 1\"");
        Assert.Equal((@"C:\p\Kerja.lnk", "Chrome.UserData.Profile1", ""), (work.Target, work.Id, work.Program));

        // Selama profil itu punya ikon sendiri, jendelanya tidak bergabung dengan Chrome biasa.
        var own = new AppMatch([new("Google Chrome", @"shell:AppsFolder\Chrome", chrome)]) { Own = [work.Id.ToUpperInvariant()] };
        var window = own.Find(work.Id, chrome);
        Assert.True(own.Is(work, window));
        Assert.False(own.Is(new(DockKind.App, "Chrome", @"shell:AppsFolder\Chrome"), window));
        Assert.Equal("Google Chrome", own.Find("Chrome", chrome).Name);

        var unlisted = Match.Pin("Permainan", @"C:\p\Permainan.lnk", "", @"D:\Permainan\seru.exe");
        Assert.True(Match.Is(unlisted, Match.Find("", @"D:\Permainan\seru.exe")));
        Assert.Equal(@"shell:AppsFolder\Microsoft.Windows.Explorer", Match.Pin("Folder", @"C:\p\Folder.lnk", "", @"C:\Windows\explorer.exe").Target);
        // Jendela baris perintah bukan milik satu pintasan tertentu.
        Assert.False(Match.Is(Match.Pin("Skrip", @"C:\p\Skrip.lnk", "", @"C:\Windows\System32\cmd.exe"), Match.Find("", @"C:\Windows\System32\cmd.exe")));
    }

    [Fact]
    public void Isi_yang_dikembalikan_tidak_menimpa_perubahan_lain()
    {
        DockItem a = new(DockKind.App, "A", "a.exe"), b = new(DockKind.App, "B", "b.exe"), c = new(DockKind.App, "C", "c.exe"), trash = new(DockKind.Trash);
        Assert.Equal([a, b, c], DockItem.PutBack([a, c], b, 1));
        Assert.Equal([c, b], DockItem.PutBack([c], b, 7)); // sementara itu isi lain ikut dilepas
        Assert.Equal([a, b], DockItem.PutBack([a, b], b, 0)); // sudah disematkan lagi
        Assert.Equal([trash], DockItem.PutBack([trash], new(DockKind.Trash), 0));
        DockItem[] clean = [a, new(DockKind.Group, "G") { Items = [b] }];
        Assert.All(clean.Zip(DockItem.Clean(clean)), p => Assert.Same(p.First, p.Second));
    }

    [Fact]
    public void Pemisah_baru_selalu_di_tempat_yang_berguna()
    {
        DockItem a = new(DockKind.App, "A", "a.exe"), b = new(DockKind.App, "B", "b.exe"), c = new(DockKind.App, "C", "c.exe"), line = new(DockKind.Separator);
        Assert.Equal([a, line, b, c], DockItem.Separate([a, b, c], 1));
        Assert.Equal([a, b, line, c], DockItem.Separate([a, b, c], 3)); // bukan di ujung
        Assert.Equal([a, line, b, line, c], DockItem.Separate([a, b, line, c], 3)); // tidak menempel pada pemisah lain
        Assert.Equal([a, line, b], DockItem.Separate([a, line, b], 1)); // tidak ada tempat lagi
        Assert.Equal([a], DockItem.Separate([a], 0));
        Assert.Empty(DockItem.Separate([], 0));
    }
}

public class SvgTextTests
{
    [Fact]
    public void Alamat_luar_dan_skrip_dibuang_gambarnya_tetap()
    {
        string clean = SvgText.Clean("""
            <?xml version="1.0"?><!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd">
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 10 10" onload="x()">
            <defs><linearGradient id="g"/></defs><script>jahat()</script><image href="https://jahat.id/a.png"/><style>@import url(https://jahat.id/a.css);</style>
            <a href="https://jahat.id"><path d="M0 0h10v10z" fill="url(#g)"/></a><use xlink:href="#g"/><use xlink:href="https://jahat.id/b.svg#x"/><rect width="4" fill="url(https://jahat.id/c.svg#y)"/></svg>
            """);
        Assert.DoesNotContain("jahat", clean);
        Assert.DoesNotContain("onload", clean);
        Assert.Contains("fill=\"url(#g)\"", clean);
        Assert.Contains("xlink:href=\"#g\"", clean);
        Assert.Contains("viewBox=\"0 0 10 10\"", clean);
    }

    [Theory]
    [InlineData("bukan xml"), InlineData("<html/>")]
    public void Bukan_svg_ditolak(string text) => Assert.Throws<System.Xml.XmlException>(() => SvgText.Clean(text));
}

public class BarRulesTests
{
    [Fact]
    public void Isi_bar_tidak_berulang_di_kedua_sisi()
    {
        var (left, right) = BarRules.Clean([BarItem.Logo, BarItem.Clock, BarItem.Clock], [BarItem.Clock, BarItem.Wifi, (BarItem)99]);
        Assert.Equal([BarItem.Logo, BarItem.Clock], left);
        Assert.Equal([BarItem.Wifi], right);
        Assert.Equal((BarRules.DefaultLeft.Length, BarRules.DefaultRight.Length), (BarRules.Clean(null, null).Left.Length, BarRules.Clean(null, null).Right.Length));
    }

    [Fact]
    public void Warna_teks_mengikuti_yang_terlihat_di_belakang_bar()
    {
        (byte, byte, byte) dark = (18, 18, 21), white = (250, 250, 252), sky = (150, 200, 240), night = (20, 24, 40);
        Assert.False(BarRules.NeedsDarkText(dark, 90, sky));
        Assert.True(BarRules.NeedsDarkText(dark, 10, sky)); // hampir bening di atas langit cerah
        Assert.False(BarRules.NeedsDarkText(dark, 10, night));
        Assert.True(BarRules.NeedsDarkText(white, 80, night));
    }
}

public class StartLayoutTests
{
    [Fact]
    public void Sematan_menu_mulai_windows_terbaca()
    {
        var pins = StartLayout.Read("\uFEFF" + """{"pinnedList":[{"packagedAppId":"Pengaturan_abc!App"},{"desktopAppLink":"%ALLUSERSPROFILE%\\Word.lnk"},{"desktopAppId":"Chrome"},{"lain":1},5]}""");
        Assert.Equal([new("Pengaturan_abc!App", ""), new("", @"%ALLUSERSPROFILE%\Word.lnk"), new("Chrome", "")], pins);
    }

    [Theory]
    [InlineData("rusak"), InlineData("{}"), InlineData("""{"pinnedList":{}}""")]
    public void Susunan_yang_tidak_dikenal_dianggap_kosong(string json) => Assert.Empty(StartLayout.Read(json));

    [Theory]
    [InlineData("Uninstall Aplikasi", true), InlineData("Aplikasi Help", true), InlineData("Helper Pro", false), InlineData("User Manual", true), InlineData("Excel", false)]
    public void Pencopot_dan_bantuan_disaring(string name, bool noise) => Assert.Equal(noise, StartLayout.IsNoise(name));

    [Theory]
    [InlineData("excel", "E"), InlineData("Évernote", "E"), InlineData("7-Zip", "#"), InlineData(" ", "#")]
    public void Aplikasi_dikelompokkan_menurut_huruf(string name, string letter) => Assert.Equal(letter, StartLayout.Letter(name));
}

public class RecencyTests
{
    [Fact]
    public void Yang_terakhir_dipakai_di_depan_dan_yang_hilang_dibuang()
    {
        var order = new Recency<string>();
        order.Keep(["a", "b", "c"]);
        Assert.Equal(["a", "b", "c"], order.Items);
        order.Touch("c");
        order.Touch("b");
        Assert.Equal(["b", "c", "a"], order.Items);
        order.Keep(["a", "b", "d"]);
        Assert.Equal(["b", "a", "d"], order.Items);
    }
}

public class DockDragTests
{
    // Lima isi selebar 40 dengan jarak 10; celahnya di urutan ke-1, dan isi terakhir adalah grup.
    private static readonly double[] Open = [40, 40, 40, 40, 40];
    private static bool Group(int item) => item == 3;

    [Theory]
    [InlineData(70, 1, -1)]   // tepat di celahnya sendiri
    [InlineData(25, 1, -1)]   // belum melewati tengah tetangga kiri
    [InlineData(15, 0, -1)]
    [InlineData(118, 1, -1)]  // belum melewati tengah tetangga kanan
    [InlineData(122, 2, -1)]
    [InlineData(172, 3, -1)]
    [InlineData(205, 3, -1)]  // tepi kiri grup: masih di depannya
    [InlineData(220, 1, 3)]   // tengah grup: masuk grup dan celahnya tidak pindah
    [InlineData(239, 4, -1)]  // tepi kanan grup: di belakangnya
    public void Celah_mengikuti_letak_yang_terlihat(double x, int gap, int into) => Assert.Equal((gap, into), DockMath.Drag(Open, 10, 1, x, Group));

    [Fact]
    public void Celah_tidak_bolak_balik_saat_mouse_diam()
    {
        for (double x = 0; x < 250; x += 0.5)
        {
            var first = DockMath.Drag(Open, 10, 1, x, Group);
            // Semua isi sama lebar, jadi susunannya tidak berubah saat celahnya pindah.
            Assert.Equal(first, DockMath.Drag(Open, 10, first.Gap, x, Group));
        }
    }
}
