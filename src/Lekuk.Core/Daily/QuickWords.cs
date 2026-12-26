using System.Reflection;
using System.Text.Json;

namespace Lekuk.Core.Daily;

/// <summary>
/// Kata-kata satu bahasa untuk membaca jadwal, pengulangan, dan uang dari kalimat biasa, disimpan di Bahasa/kata.*.json.
/// Setiap isinya potongan regex tanpa memedulikan huruf besar.
/// </summary>
public sealed class QuickWords
{
    // Hari yang dekat
    public string[] Today { get; set; } = [];
    public string[] Tomorrow { get; set; } = [];
    public string[] AfterTomorrow { get; set; } = [];
    public string[] NextWeek { get; set; } = [];
    public string[] NextMonth { get; set; } = [];

    // Bagian hari: sekitar 08.00, 13.00, 16.00, dan 19.00
    public string[] Morning { get; set; } = [];
    public string[] Noon { get; set; } = [];
    public string[] Afternoon { get; set; } = [];
    public string[] Night { get; set; } = [];
    public string[] Tonight { get; set; } = [];
    /// <summary>Bagian hari ini, dengan {p} sebagai tempat bagian harinya: "nanti {p}", "this {p}".</summary>
    public string[] ThisPart { get; set; } = [];
    /// <summary>Kata di antara hari atau jam dan bagian harinya: "in the", "por la".</summary>
    public string[] PartLink { get; set; } = [];
    /// <summary>Bagian hari boleh ditulis di depan hari atau jamnya: "akşam 8'de".</summary>
    public bool PartFirst { get; set; }
    /// <summary>Malam sebelum hari yang disebut: "malam minggu".</summary>
    public string[] Eve { get; set; } = [];

    // Hari dan tanggal
    /// <summary>Tujuh isi, mulai Senin.</summary>
    public string[] Weekdays { get; set; } = [];
    public string[] DayLead { get; set; } = [];
    public string[] DayTail { get; set; } = [];
    /// <summary>Dua belas isi, mulai Januari.</summary>
    public string[] Months { get; set; } = [];
    /// <summary>Bulan boleh di depan: "Dec 25".</summary>
    public bool MonthFirst { get; set; }
    /// <summary>"25.12" berarti tanggal, bukan jam.</summary>
    public bool DotDates { get; set; }
    public string[] DateLead { get; set; } = [];
    public string[] DateLink { get; set; } = [];
    /// <summary>Tanggal tanpa bulan, dengan {d} sebagai tempat angkanya: "tgl {d}".</summary>
    public string[] DayNumber { get; set; } = [];

    // Jam
    public string[] At { get; set; } = [];
    /// <summary>Di antara jam dan menit; bawaannya titik atau titik dua.</summary>
    public string[] ClockSeparator { get; set; } = [];
    /// <summary>Kata setelah jam yang tidak menandakan apa-apa: "часов".</summary>
    public string[] ClockTail { get; set; } = [];
    /// <summary>Akhiran yang sudah cukup menandakan jam: "10h", "10'da".</summary>
    public string[] ClockMark { get; set; } = [];
    public string[] Am { get; set; } = [];
    public string[] Pm { get; set; } = [];
    /// <summary>"setengah 8" berarti 7.30.</summary>
    public string[] HalfTo { get; set; } = [];
    /// <summary>"half past 8" berarti 8.30.</summary>
    public string[] HalfPast { get; set; } = [];
    /// <summary>"8 y media" berarti 8.30.</summary>
    public string[] HalfAfter { get; set; } = [];
    /// <summary>Saat yang punya nama, dalam jam: tengah hari 12, tengah malam 24.</summary>
    public Dictionary<string, int> Moments { get; set; } = [];
    public string[] RangeLead { get; set; } = [];
    public string[] To { get; set; } = [];

    // Jarak waktu
    public string[] Minute { get; set; } = [];
    public string[] Hour { get; set; } = [];
    public string[] Day { get; set; } = [];
    public string[] Week { get; set; } = [];
    /// <summary>Jarak tanpa angka, dalam menit: "setengah jam" 30.</summary>
    public Dictionary<string, int> Spans { get; set; } = [];
    public string[] In { get; set; } = [];
    public string[] Later { get; set; } = [];

    // Peran waktunya. Hanya dibaca bila menempel pada waktunya, supaya kata yang sama di judul tetap utuh.
    /// <summary>Kata biasa untuk menulis waktu mulai: "mulai", "from".</summary>
    public string StartText { get; set; } = "";
    public string[] From { get; set; } = [];
    public string[] FromAfter { get; set; } = [];
    /// <summary>Seperti <see cref="From"/>, juga dibaca di awal kalimat: "mulai kerja besok".</summary>
    public string[] Begin { get; set; } = [];
    public string[] By { get; set; } = [];
    public string[] ByAfter { get; set; } = [];
    public string[] Loose { get; set; } = [];

    // Pengulangan
    public string[] Daily { get; set; } = [];
    public string[] Every { get; set; } = [];
    public string[] EveryTail { get; set; } = [];
    /// <summary>Kata di depan nama hari yang sudah berarti sepekan sekali: "los lunes", "по пятницам".</summary>
    public string[] Weekly { get; set; } = [];
    /// <summary>Senin sampai Jumat: "hari kerja".</summary>
    public string[] Workday { get; set; } = [];
    public string[] Monthly { get; set; } = [];
    public string[] Yearly { get; set; } = [];
    /// <summary>Di antara dua hari: "senin dan kamis".</summary>
    public string[] And { get; set; } = [];

    // Uang
    public string[] Thousand { get; set; } = [];
    public string[] Million { get; set; } = [];
    public string[] Billion { get; set; } = [];
    public string[] Currency { get; set; } = [];
    /// <summary>Kata di antara jumlah dan keterangannya: "untuk", "for".</summary>
    public string[] MoneyLink { get; set; } = [];
    public string[] Income { get; set; } = [];
    /// <summary>Kategori bawaan, dengan nama Indonesianya sebagai kunci. Yang lebih dulu disebut menang.</summary>
    public Dictionary<string, string[]> Categories { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>Kata bahasa ini ditambah kata Inggris, yang sering tercampur dalam bahasa apa pun.</summary>
    public static QuickWords For(string code) => Load(code) is { } own && code != "en" ? own.With(Load("en")!) : Load("en")!;

    public static QuickWords? Load(string code)
    {
        using var stream = typeof(QuickWords).Assembly.GetManifestResourceStream($"Lekuk.Core.Bahasa.kata.{code}.json");
        return stream is null ? null : JsonSerializer.Deserialize<QuickWords>(stream, Options);
    }

    public static QuickWords Parse(string json) => JsonSerializer.Deserialize<QuickWords>(json, Options) ?? new();

    public QuickWords With(QuickWords other)
    {
        var all = new QuickWords();
        foreach (var p in typeof(QuickWords).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            p.SetValue(all, (p.GetValue(this), p.GetValue(other)) switch
            {
                (string[] a, string[] b) when p.Name is nameof(Weekdays) or nameof(Months) => a.Length == 0 ? b : a.Zip(b, (x, y) => $"{x}|{y}").ToArray(),
                (string[] a, string[] b) => a.Concat(b).Distinct().ToArray(),
                (Dictionary<string, int> a, Dictionary<string, int> b) => a.Concat(b.Where(x => !a.ContainsKey(x.Key))).ToDictionary(),
                (Dictionary<string, string[]> a, Dictionary<string, string[]> b) => a.Keys.Union(b.Keys).ToDictionary(k => k, k => a.GetValueOrDefault(k, []).Concat(b.GetValueOrDefault(k, [])).ToArray()),
                (bool a, bool b) => p.Name == nameof(MonthFirst) ? a || b : a,
                var (a, _) => a,
            });
        return all;
    }
}
