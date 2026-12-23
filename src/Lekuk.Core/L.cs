using System.Globalization;
using System.Text.Json;

namespace Lekuk.Core;

public enum AppLanguage { Windows, Indonesian, Malay, English, Arabic, Russian, Spanish, Portuguese, Turkish, Polish }

/// <summary>Auto berarti mengikuti format jam Windows.</summary>
public enum ClockStyle { Auto, Hours24, Hours12 }

/// <param name="Name">Nama bahasa dalam bahasanya sendiri, supaya tetap terbaca bila bahasa tampilannya salah pilih.</param>
public sealed record LanguageInfo(AppLanguage Id, string Code, string Culture, string Name);

/// <summary>Terjemahan dengan teks Indonesia sebagai kunci. Teks tanpa terjemahan tampil apa adanya.</summary>
public static class L
{
    /// <summary>Pemisah bentuk jamak di dalam terjemahan, misalnya "{0} task¦{0} tasks".</summary>
    public const char Plurals = '¦';

    public static readonly LanguageInfo[] All =
    [
        new(AppLanguage.Indonesian, "id", "id-ID", "Bahasa Indonesia"), new(AppLanguage.Malay, "ms", "ms-MY", "Bahasa Melayu"), new(AppLanguage.English, "en", "en-US", "English"),
        new(AppLanguage.Arabic, "ar", "ar-EG", "العربية"), new(AppLanguage.Russian, "ru", "ru-RU", "Русский"), new(AppLanguage.Spanish, "es", "es-ES", "Español"),
        new(AppLanguage.Portuguese, "pt", "pt-BR", "Português"), new(AppLanguage.Turkish, "tr", "tr-TR", "Türkçe"), new(AppLanguage.Polish, "pl", "pl-PL", "Polski"),
    ];

    private static IReadOnlyDictionary<string, string> _map = new Dictionary<string, string>();

    public static LanguageInfo Current { get; private set; } = All[0];
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("id-ID");
    public static bool IsRightToLeft => Current.Id == AppLanguage.Arabic;
    public static bool Is24Hour { get; private set; } = true;

    /// <summary>Mencatat setiap teks yang diminta, untuk mencari yang belum diterjemahkan.</summary>
    public static Action<string>? Asked { get; set; }

    /// <summary>Bahasa untuk pilihan ini; bahasa Windows yang belum didukung menjadi Inggris.</summary>
    public static LanguageInfo Resolve(AppLanguage language, CultureInfo windows) =>
        All.FirstOrDefault(l => l.Id == language) ?? All.FirstOrDefault(l => l.Code == windows.TwoLetterISOLanguageName) ?? All.First(l => l.Code == "en");

    /// <param name="windows">Bahasa tampilan Windows.</param>
    /// <param name="region">Format wilayah Windows; dipakai bila bahasanya sama, supaya pilihan pengguna di Windows ikut berlaku.</param>
    public static void Use(AppLanguage language, CultureInfo windows, CultureInfo? region = null)
    {
        Current = Resolve(language, windows);
        Culture = region?.TwoLetterISOLanguageName == Current.Code ? region : CultureInfo.GetCultureInfo(Current.Culture);
        _map = Current.Code == "id" ? new Dictionary<string, string>() : Load(Current.Code);
    }

    /// <param name="region">Format wilayah Windows, untuk pilihan otomatis.</param>
    public static void UseClock(ClockStyle style, CultureInfo region) =>
        Is24Hour = style == ClockStyle.Auto ? region.DateTimeFormat.ShortTimePattern.Contains('H') : style == ClockStyle.Hours24;

    public static string T(string text)
    {
        Asked?.Invoke(text);
        return _map.TryGetValue(text, out var found) ? found : text;
    }

    public static string T(string format, params object?[] values)
    {
        string text = T(format);
        if (text.Contains(Plurals))
        {
            string[] forms = text.Split(Plurals);
            long count = values.Select(v => v switch { int i => i, long l => l, _ => (long?)null }).FirstOrDefault(n => n is not null) ?? 0;
            text = forms[Math.Min(PluralForm(Current.Code, Math.Abs(count)), forms.Length - 1)];
        }
        return string.Format(Culture, text, values);
    }

    /// <summary>Urutan bentuk jamak untuk jumlah ini, menurut aturan CLDR.</summary>
    public static int PluralForm(string code, long n) => code switch
    {
        "en" or "es" => n == 1 ? 0 : 1,
        "pt" => n is 0 or 1 ? 0 : 1,
        "ru" => n % 10 == 1 && n % 100 != 11 ? 0 : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? 1 : 2,
        "pl" => n == 1 ? 0 : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? 1 : 2,
        "ar" => n switch { 0 => 0, 1 => 1, 2 => 2, _ => n % 100 is >= 3 and <= 10 ? 3 : n % 100 >= 11 ? 4 : 5 },
        _ => 0, // Indonesia, Melayu, dan Turki tidak mengubah kata setelah angka
    };

    /// <summary>Banyaknya bentuk jamak yang diharapkan di berkas terjemahan.</summary>
    public static int PluralForms(string code) => code switch { "en" or "es" or "pt" => 2, "ru" or "pl" => 3, "ar" => 6, _ => 1 };

    /// <summary>Jam menurut pilihan pengguna: "14.05", "14:05", atau "2:05 PM".</summary>
    public static string Clock(DateTime time, bool seconds = false) => Clock(time, seconds, true);
    public static string Clock(TimeOnly time) => Clock(DateTime.UnixEpoch + time.ToTimeSpan());

    /// <summary>Jam yang bisa diketik ulang dan selalu bisa dibaca kembali, apa pun formatnya.</summary>
    public static string TypedClock(TimeOnly time) => time.ToString(Current.Code == "id" ? "HH.mm" : "HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Jam tanpa AM/PM, untuk angka besar yang keterangannya ditulis terpisah lewat <see cref="HalfDay"/>.</summary>
    public static string BigClock(DateTime time, bool seconds = false) => Clock(time, seconds, false);

    /// <summary>AM atau PM; kosong bila memakai 24 jam.</summary>
    public static string HalfDay(DateTime time) => Is24Hour ? "" : time.ToString("tt", Culture) is { Length: > 0 } half ? half : time.Hour < 12 ? "AM" : "PM";

    private static string Clock(DateTime time, bool seconds, bool half)
    {
        string dot = Current.Code == "id" ? "." : ":";
        string text = time.ToString(Is24Hour ? $"HH'{dot}'mm" : $"h'{dot}'mm", Culture) + (seconds ? dot + time.ToString("ss", Culture) : "");
        return half && !Is24Hour ? $"{text} {HalfDay(time)}" : text;
    }

    public static IReadOnlyDictionary<string, string> Load(string code)
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream($"Lekuk.Core.Bahasa.{code}.json");
        return stream is null ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
