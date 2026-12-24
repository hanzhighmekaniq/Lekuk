using System.Globalization;
using Lekuk.Core.Daily;

namespace Lekuk.Core;

/// <summary>Kebiasaan setempat menurut kode negara dua huruf.</summary>
public static class HomeCountry
{
    // Nama kalender hari libur umum di Google.
    private static readonly Dictionary<string, string> HolidayNames = new()
    {
        ["ID"] = "id.indonesian", ["MY"] = "ms.malaysia", ["SG"] = "en.singapore", ["US"] = "en.usa", ["GB"] = "en.uk", ["AU"] = "en.australian", ["CA"] = "en.canadian",
        ["IN"] = "en.indian", ["PH"] = "en.philippines", ["ES"] = "es.spain", ["MX"] = "es.mexican", ["AR"] = "es.ar", ["CO"] = "es.co", ["CL"] = "es.cl",
        ["BR"] = "pt.brazilian", ["PT"] = "pt.portuguese", ["TR"] = "tr.turkish", ["PL"] = "pl.polish", ["RU"] = "ru.russian", ["KZ"] = "ru.kz", ["BY"] = "ru.by",
        ["EG"] = "ar.eg", ["SA"] = "ar.sa", ["AE"] = "ar.ae", ["MA"] = "ar.ma",
    };

    /// <summary>Alamat kalender hari libur negara ini; null bila belum tersedia.</summary>
    public static string? Holidays(string country) => HolidayNames.TryGetValue(country, out var name) ? $"https://calendar.google.com/calendar/ical/{name}%23holiday%40group.v.calendar.google.com/public/basic.ics" : null;

    /// <summary>Nama negara dalam bahasanya sendiri.</summary>
    public static string Name(string country) => Region(country)?.NativeName ?? country;

    public static PrayerMethod Prayer(string country) => country switch
    {
        "ID" => PrayerMethod.Kemenag,
        "MY" or "BN" => PrayerMethod.Jakim,
        "SG" => PrayerMethod.Muis,
        "TR" => PrayerMethod.Turkey,
        "US" or "CA" => PrayerMethod.NorthAmerica,
        "PK" or "IN" or "BD" or "AF" => PrayerMethod.Karachi,
        "SA" or "AE" or "QA" or "KW" or "BH" or "OM" or "YE" => PrayerMethod.UmmAlQura,
        "EG" or "SD" or "LY" or "SY" or "LB" => PrayerMethod.Egypt,
        _ => PrayerMethod.MuslimWorldLeague,
    };

    /// <summary>Nilai awal untuk pemasangan baru. Semuanya bisa diganti di Pengaturan.</summary>
    public static void Apply(AppSettings s, string country)
    {
        if (Region(country) is not { } region) return;
        // Tanda arah tulisan tidak ikut disimpan.
        string symbol = string.Concat(region.CurrencySymbol.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Trim();
        if (symbol.Length is > 0 and <= 5) s.Currency = symbol;
        s.Fahrenheit = !region.IsMetric && country == "US";
        s.PrayerMethod = Prayer(country);
        // Data ICU menyebut Minggu untuk Indonesia, padahal kalender di sini umumnya mulai Senin.
        s.WeekStart = country != "ID" && Culture(country)?.DateTimeFormat.FirstDayOfWeek == DayOfWeek.Sunday ? DayOfWeek.Sunday : DayOfWeek.Monday;
    }

    private static CultureInfo? Culture(string country) => CultureInfo.GetCultures(CultureTypes.SpecificCultures).FirstOrDefault(c => c.Name.EndsWith("-" + country, StringComparison.Ordinal));

    private static RegionInfo? Region(string country)
    {
        // Wilayah dari nama budaya memuat nama negara dalam bahasa setempat.
        try { return country.Length == 2 && country.All(char.IsAsciiLetterUpper) ? new RegionInfo(Culture(country)?.Name ?? country) : null; }
        catch (ArgumentException) { return null; }
    }
}
