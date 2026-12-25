using System.Globalization;
using System.Text.Json;
using Lekuk.Core;
using Lekuk.Core.Chat;
using Lekuk.Core.Control;
using Lekuk.Core.Daily;
using Lekuk.Core.Search;
using Lekuk.Core.Widgets;

namespace Lekuk.Tests;

/// <summary>Konversi mata uang, terjemahan, fase bulan, dan pengaturan tampilan baru.</summary>
public class NusaTests
{
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID"), En = CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData("100usd to idr", 100, "USD", "IDR")]
    [InlineData("100 usd", 100, "USD", "")]
    [InlineData("$100", 100, "USD", "")]
    [InlineData("Rp 50rb ke ringgit", 50000, "IDR", "MYR")]
    [InlineData("50rb ke ringgit", 50000, "", "MYR")]
    [InlineData("1,5 juta rupiah dalam dolar", 1500000, "IDR", "USD")]
    [InlineData("12.500 yen = idr", 12500, "JPY", "IDR")]
    [InlineData("20 € en dólares", 20, "EUR", "USD")]
    [InlineData("100 рублей в евро", 100, "RUB", "EUR")]
    public void Konversi_dikenali(string text, int amount, string from, string to) => Assert.Equal(new CurrencyQuery(amount, from, to), Currency.Parse(text, Id));

    [Theory]
    [InlineData("kalkulator")]
    [InlineData("50rb")]
    [InlineData("100 x 4")]
    [InlineData("15% dari 80rb")]
    [InlineData("3 apel")]
    [InlineData("usd")]
    [InlineData("100 usd to usd")]
    [InlineData("rp 100 usd")]
    [InlineData("jam 10")]
    [InlineData("")]
    public void Yang_bukan_konversi_diabaikan(string text) => Assert.Null(Currency.Parse(text, Id));

    [Fact]
    public void Kurs_dibaca_dan_dihitung_lewat_dolar()
    {
        var rates = CurrencyRates.Read("""{"result":"success","time_last_update_unix":1798156951,"base_code":"USD","rates":{"USD":1,"IDR":16000,"MYR":4,"X":"y","NOL":0}}""");
        Assert.Equal(12.5m, rates.Convert(50_000, "IDR", "MYR"));
        Assert.Null(rates.Convert(1, "USD", "NOL"));
        Assert.Equal(2026, rates.At.Year);
        Assert.Throws<JsonException>(() => CurrencyRates.Read("""{"base_code":"EUR","rates":{"USD":1}}"""));
        Assert.Throws<JsonException>(() => CurrencyRates.Read("[]"));
        Assert.ThrowsAny<JsonException>(() => CurrencyRates.Read("<html>"));
    }

    [Fact]
    public void Uang_ditulis_menurut_kebiasaan()
    {
        Assert.Equal("1.625.000 IDR", Currency.Format(1_625_000.4m, "IDR", Id));
        Assert.Equal("12.50 USD", Currency.Format(12.5m, "USD", En));
        Assert.Equal("0.000062 USD", Currency.Format(0.0000615m, "USD", En));
        Assert.Equal(("IDR", "USD"), (Currency.Local(Id), Currency.Local(En)));
        Assert.Equal("USD", Currency.Local(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("ja>en\nHello", "ja", "en", "Hello")]
    [InlineData("ID > EN\n\nGood morning\n\nSee you", "id", "en", "Good morning\n\nSee you")]
    [InlineData("ja>", null, null, "")]
    [InlineData("ja>en", "ja", "en", "")]
    [InlineData("Hello there, friend", null, null, "Hello there, friend")]
    public void Jawaban_terjemahan_dibaca_selagi_mengalir(string answer, string? from, string? to, string text) => Assert.Equal(new Translation(from, to, text), Translation.Read(answer));

    [Fact]
    public void Nama_bahasa_mengikuti_bahasa_pengguna()
    {
        Assert.Equal("Japanese", Translation.Name("ja", En));
        Assert.All(Translation.Languages, code => Assert.True(Translation.Name(code, En).Length > 2, code));
        Assert.Contains("Japanese", Translation.Prompt("ja", "en"));
    }

    [Theory]
    [InlineData("2026-01-03", "Bulan purnama")]
    [InlineData("2026-01-18", "Bulan baru")]
    [InlineData("2026-12-24", "Bulan purnama")]
    [InlineData("2026-12-09", "Bulan baru")]
    [InlineData("2026-12-17", "Kuartal pertama")]
    public void Fase_bulan_sesuai_almanak(string day, string name) => Assert.Equal(name, Moon.At(DateTimeOffset.Parse(day + "T12:00:00Z", CultureInfo.InvariantCulture)).Name);

    [Fact]
    public void Terang_bulan_dan_hitungan_purnama()
    {
        Assert.Equal((0, 1), (new Moon(0).Lit, new Moon(0.5).Lit));
        Assert.Equal((0, 15), (new Moon(0.5).DaysToFull, new Moon(0).DaysToFull));
        Assert.True(new Moon(0.75).DaysToFull is 22);
    }

    [Fact]
    public void Pengaturan_baru_dijaga_wajar()
    {
        var s = new AppSettings
        {
            GlassBlur = 500, GlassTint = 0, LyricsLines = 4, LyricsSize = 5, LyricsWidth = 9000, LyricsBackOpacity = 0, TranslateTo = "xx", CurrencyHome = "zzz",
            TodayWidgets = [WidgetKind.Gallery, WidgetKind.Moon, WidgetKind.Moon],
        }.Normalize();
        Assert.Equal((100, 20, 5, 18, 1100, 20), (s.GlassBlur, s.GlassTint, s.LyricsLines, s.LyricsSize, s.LyricsWidth, s.LyricsBackOpacity));
        Assert.Equal(("", ""), (s.TranslateTo, s.CurrencyHome));
        Assert.Equal([WidgetKind.Weather, WidgetKind.Prayer], s.TodayWidgets);
        Assert.Equal([WidgetKind.Moon, WidgetKind.Water], new AppSettings { TodayWidgets = [WidgetKind.Moon, WidgetKind.Water] }.Normalize().TodayWidgets);
    }

    [Fact]
    public void Halaman_baru_menyelip_di_sebelah_pendahulunya()
    {
        NotchPage[] old = [.. Enum.GetValues<NotchPage>().Except([NotchPage.Today, NotchPage.Translate])];
        var s = new AppSettings { Pages = [NotchPage.Music, NotchPage.Home, NotchPage.Tasks], KnownPages = old }.Normalize();
        Assert.Equal([NotchPage.Music, NotchPage.Home, NotchPage.Today, NotchPage.Translate, NotchPage.Tasks], s.Pages);
        Assert.Equal(s.Pages, s.Normalize().Pages);
        Assert.Equal([NotchPage.Music, NotchPage.Today], new AppSettings { Pages = [NotchPage.Music], KnownPages = [.. Enum.GetValues<NotchPage>().Except([NotchPage.Today])] }.Normalize().Pages);
    }

    [Fact]
    public void Pintasan_baca_layar_tersedia_untuk_pengaturan_lama() =>
        Assert.Equal("Ctrl+Shift+2", Hotkey.Normalize([new(HotkeyAction.Search, "Alt+Space")]).Single(h => h.Action == HotkeyAction.ReadText).Combo?.ToString());
}
