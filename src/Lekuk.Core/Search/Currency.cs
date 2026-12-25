using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lekuk.Core.Search;

/// <param name="From">Kosong berarti mata uang pengguna sendiri, begitu juga <paramref name="To"/>.</param>
public sealed record CurrencyQuery(decimal Amount, string From, string To);

/// <summary>Kurs terhadap dolar Amerika.</summary>
public sealed record CurrencyRates(DateTimeOffset At, Dictionary<string, decimal> PerDollar)
{
    /// <exception cref="JsonException">Isinya bukan kurs.</exception>
    public static CurrencyRates Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("base_code", out var home) || home.GetString() != "USD" || !root.TryGetProperty("rates", out var rates) || rates.ValueKind != JsonValueKind.Object)
            throw new JsonException("Bukan kurs.");
        var found = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var rate in rates.EnumerateObject())
            if (rate.Value.ValueKind == JsonValueKind.Number && rate.Value.TryGetDecimal(out decimal value) && value > 0) found[rate.Name] = value;
        if (found.Count == 0) throw new JsonException("Kursnya kosong.");
        long at = root.TryGetProperty("time_last_update_unix", out var time) && time.TryGetInt64(out long unix) ? unix : 0;
        return new(DateTimeOffset.FromUnixTimeSeconds(at), found);
    }

    public decimal? Convert(decimal amount, string from, string to) =>
        PerDollar.TryGetValue(from, out decimal a) && PerDollar.TryGetValue(to, out decimal b) ? amount / a * b : null;
}

/// <summary>Konversi mata uang di kotak cari, misalnya "100usd to idr" atau "Rp 50rb ke ringgit".</summary>
public static partial class Currency
{
    // Hanya yang umum: kode tiga huruf lain terlalu mirip kata biasa.
    private static readonly HashSet<string> Codes =
    [
        "USD", "EUR", "GBP", "JPY", "IDR", "MYR", "SGD", "AUD", "NZD", "CAD", "CHF", "CNY", "HKD", "TWD", "KRW", "THB", "VND", "PHP", "INR", "PKR", "BDT", "SAR", "AED", "QAR", "KWD", "BHD", "OMR", "JOD",
        "EGP", "TRY", "RUB", "UAH", "PLN", "CZK", "HUF", "RON", "SEK", "NOK", "DKK", "BRL", "MXN", "ARS", "CLP", "COP", "PEN", "ZAR", "NGN", "KES", "MAD", "ILS", "BND", "KZT", "UZS",
    ];

    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["$"] = "USD", ["us$"] = "USD", ["dolar"] = "USD", ["dollar"] = "USD", ["dollars"] = "USD", ["dólar"] = "USD", ["dólares"] = "USD", ["доллар"] = "USD", ["доллара"] = "USD", ["долларов"] = "USD",
        ["rp"] = "IDR", ["rupiah"] = "IDR", ["€"] = "EUR", ["euro"] = "EUR", ["euros"] = "EUR", ["евро"] = "EUR", ["£"] = "GBP", ["pound"] = "GBP", ["pounds"] = "GBP", ["poundsterling"] = "GBP",
        ["¥"] = "JPY", ["yen"] = "JPY", ["rm"] = "MYR", ["ringgit"] = "MYR", ["riyal"] = "SAR", ["real"] = "BRL", ["reais"] = "BRL", ["won"] = "KRW", ["₩"] = "KRW", ["yuan"] = "CNY", ["rmb"] = "CNY", ["baht"] = "THB", ["฿"] = "THB",
        ["dong"] = "VND", ["₫"] = "VND", ["rupee"] = "INR", ["rupees"] = "INR", ["₹"] = "INR", ["lira"] = "TRY", ["₺"] = "TRY", ["dirham"] = "AED", ["s$"] = "SGD", ["a$"] = "AUD",
        ["₽"] = "RUB", ["rubel"] = "RUB", ["ruble"] = "RUB", ["rubles"] = "RUB", ["рубль"] = "RUB", ["рубля"] = "RUB", ["рублей"] = "RUB",
    };

    /// <returns>Null bila teksnya bukan konversi mata uang.</returns>
    public static CurrencyQuery? Parse(string text, CultureInfo culture)
    {
        if (text.Length > 80 || Shape().Match(text.Trim().ToLowerInvariant()) is not { Success: true } match) return null;
        string before = match.Groups["before"].Value, after = match.Groups["after"].Value, to = match.Groups["to"].Value;
        // Satu nama saja, di depan atau di belakang angkanya. Tanpa nama, tujuannya harus disebut: "50rb ke ringgit".
        if (before.Length > 0 && after.Length > 0 || before.Length + after.Length + to.Length == 0) return null;
        if ((before.Length + after.Length == 0 ? "" : Code(before + after)) is not { } from || Calculator.Number(match.Groups["amount"].Value, culture) is not { } amount) return null;
        if (to.Length == 0) return new(amount, from, "");
        return Code(to) is { } target && target != from ? new(amount, from, target) : null;
    }

    public static string? Code(string name)
    {
        name = name.Trim().TrimEnd('.');
        return Names.GetValueOrDefault(name) ?? (Codes.Contains(name.ToUpperInvariant()) ? name.ToUpperInvariant() : null);
    }

    /// <summary>Mata uang di wilayah ini, atau dolar bila tidak dikenal.</summary>
    public static string Local(CultureInfo culture)
    {
        try { return new RegionInfo(culture.Name).ISOCurrencySymbol is { Length: 3 } code && code != "XDR" ? code : "USD"; }
        catch (ArgumentException) { return "USD"; }
    }

    public static string Format(decimal value, string code, CultureInfo culture) =>
        value.ToString(Math.Abs(value) >= 1000 && code is "IDR" or "JPY" or "KRW" or "VND" ? "#,0" : Math.Abs(value) >= 1 || value == 0 ? "#,0.00" : "0.00####", culture) + " " + code;

    [GeneratedRegex(@"^(?<before>[^\d\s.,()+*/=-]{1,12})?\s*(?<amount>\d[\d.,]*(?:\s*(?:ribu|rb|juta|jt)(?![a-z]))?)\s*(?<after>[^\d\s.,()+*/=-]{1,12})?(?:\s*(?:=|->|→|(?<=\s)(?:to|ke|in|dalam|en|a|в)(?=\s))\s*(?<to>[^\d\s.,()+*/=-]{1,12})\.?)?\s*=?$")]
    private static partial Regex Shape();
}
