using System.Globalization;
using Lekuk.Core;

namespace Lekuk.Tests;

/// <summary>Bahasa dipakai bersama semua tes, jadi tes yang menggantinya berjalan sendiri dan mengembalikannya.</summary>
[CollectionDefinition("Bahasa", DisableParallelization = true)]
public class LanguageCollection;

[Collection("Bahasa")]
public class LanguageTests : IDisposable
{
    private static CultureInfo C(string name) => CultureInfo.GetCultureInfo(name);

    public void Dispose()
    {
        L.Use(AppLanguage.Indonesian, C("en-US"));
        L.UseClock(ClockStyle.Hours24, C("en-US"));
    }

    [Theory]
    [InlineData(AppLanguage.Windows, "id-ID", "id")]
    [InlineData(AppLanguage.Windows, "es-MX", "es")]
    [InlineData(AppLanguage.Windows, "pt-PT", "en")] // belum diterjemahkan
    [InlineData(AppLanguage.Windows, "ja-JP", "en")] // belum didukung
    [InlineData(AppLanguage.Turkish, "id-ID", "tr")]
    public void Bahasa_mengikuti_pilihan_lalu_Windows(AppLanguage chosen, string windows, string expected) => Assert.Equal(expected, L.Resolve(chosen, C(windows)).Code);

    [Fact]
    public void Format_wilayah_dipakai_bila_bahasanya_sama()
    {
        L.Use(AppLanguage.English, C("en-US"), C("en-GB"));
        Assert.Equal("en-GB", L.Culture.Name);
        L.Use(AppLanguage.English, C("en-US"), C("id-ID"));
        Assert.Equal("en-US", L.Culture.Name);
    }

    [Theory]
    [InlineData(ClockStyle.Auto, "en-US", "2.05 PM")]
    [InlineData(ClockStyle.Auto, "id-ID", "14.05")]
    [InlineData(ClockStyle.Hours24, "en-US", "14.05")]
    [InlineData(ClockStyle.Hours12, "id-ID", "2.05 PM")]
    public void Jam_mengikuti_pilihan(ClockStyle style, string region, string expected)
    {
        L.Use(AppLanguage.Indonesian, C("en-US"));
        L.UseClock(style, C(region));
        Assert.Equal(expected, L.Clock(new DateTime(2026, 12, 24, 14, 5, 9)));
    }

    [Fact]
    public void Jam_12_menulis_tengah_malam_dan_detik()
    {
        L.Use(AppLanguage.English, C("en-US"));
        L.UseClock(ClockStyle.Hours12, C("en-US"));
        Assert.Equal("12:05:09 AM", L.Clock(new DateTime(2026, 12, 24, 0, 5, 9), true));
        Assert.Equal("12:05", L.BigClock(new DateTime(2026, 12, 24, 0, 5, 9)));
        Assert.Equal("AM", L.HalfDay(new DateTime(2026, 12, 24, 0, 5, 9)));
    }

    [Theory]
    [InlineData("en", 1, 0), InlineData("en", 0, 1), InlineData("en", 5, 1)]
    [InlineData("pt", 0, 0), InlineData("pt", 2, 1)]
    [InlineData("ru", 1, 0), InlineData("ru", 21, 0), InlineData("ru", 11, 2), InlineData("ru", 3, 1), InlineData("ru", 13, 2), InlineData("ru", 25, 2)]
    [InlineData("pl", 1, 0), InlineData("pl", 21, 2), InlineData("pl", 22, 1), InlineData("pl", 12, 2)]
    [InlineData("ar", 0, 0), InlineData("ar", 1, 1), InlineData("ar", 2, 2), InlineData("ar", 7, 3), InlineData("ar", 11, 4), InlineData("ar", 100, 5)]
    [InlineData("tr", 5, 0), InlineData("id", 5, 0)]
    [InlineData("en", 1.5, 1), InlineData("pt", 1.5, 0), InlineData("ru", 1.5, 1), InlineData("pl", 2.5, 1), InlineData("ar", 2.5, 5), InlineData("tr", 1.5, 0)]
    public void Bentuk_jamak_mengikuti_aturan_bahasanya(string code, double n, int form) => Assert.Equal(form, L.PluralForm(code, n));

    [Theory]
    [InlineData("Halo dunia", false), InlineData("12:30 مرحبا", true), InlineData("«Привет»", false), InlineData("שלום", true), InlineData("12.500 ♪", null), InlineData("", null)]
    public void Arah_baca_mengikuti_huruf_pertama(string text, bool? expected) => Assert.Equal(expected, L.ReadsRightToLeft(text));

    [Fact]
    public void Angka_Latin_tetap_berurutan_di_tampilan_Arab()
    {
        L.Use(AppLanguage.Arabic, System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        try
        {
            Assert.Equal(("\u200E8 px\u200E", "8 بكسل"), (L.Fixed("8 px"), L.Fixed("8 بكسل")));
            Assert.Equal("\u200E-25,000\u200F\u00A0Rp", Lekuk.Core.Daily.MoneyBook.Format(-25000, "Rp"));
            Assert.Equal("\u200E+25,000\u200F\u00A0Rp", Lekuk.Core.Daily.MoneyBook.Format(25000, "Rp", true));
            Assert.Equal(("1.5", "50 %"), (1.5.ToString(L.Culture), 0.5.ToString("P0", L.Culture).Replace('\u00A0', ' ').Replace("%", " %").Replace("  ", " ")));
        }
        finally { L.Use(AppLanguage.Indonesian, System.Globalization.CultureInfo.GetCultureInfo("id-ID")); }
        Assert.Equal("8 px", L.Fixed("8 px"));
    }

    [Fact]
    public void Angka_besar_memakai_pemisah_ribuan_dan_bentuk_jamaknya()
    {
        L.Use(AppLanguage.English, System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        try
        {
            Assert.Equal("1 day", L.T("{0} hari", new Counted(1)));
            Assert.Equal("12,500 days", L.T("{0} hari", new Counted(12500)));
            Assert.Equal("-1 day", L.T("{0} hari", -1));
            Assert.Equal("5.5 days", L.T("{0} hari", 5.5));
        }
        finally { L.Use(AppLanguage.Indonesian, System.Globalization.CultureInfo.GetCultureInfo("id-ID")); }
    }
}
