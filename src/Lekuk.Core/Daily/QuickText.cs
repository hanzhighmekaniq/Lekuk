using System.Globalization;
using System.Text.RegularExpressions;

namespace Lekuk.Core.Daily;

public sealed record QuickTask(string Title, DateTime? Start = null, DateTime? Due = null, bool AllDay = false);
public sealed record QuickReminder(string Text, int EveryMinutes, TimeOnly? At);
public sealed record QuickMoney(decimal Amount, string Category, string Note);

/// <summary>Membaca jadwal dari kalimat biasa, misalnya "rapat besok jam 10 sampai 11".</summary>
public static partial class QuickText
{
    private const string DayPart = "pagi|siang|sore|malam|morning|afternoon|evening|night";
    private const string Units = "menit|mnt|jam|hari|minggu|minutes?|mins?|hours?|days?|weeks?";

    [GeneratedRegex($@"\b(?:(?:dalam|in)\s+)?(?<n>\d{{1,3}})\s*(?<u>{Units})\s+(?:lagi|from now)\b|\bin\s+(?<n>\d{{1,3}})\s*(?<u>{Units})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Relative();

    [GeneratedRegex($@"\b(?:(?<w>hari ini|today|besok|tomorrow|lusa|minggu depan|next week|bulan depan|next month)|(?:nanti\s+)?(?<p>{DayPart})\s+ini|nanti\s+(?<p>{DayPart})|(?<p>tonight))\b(?:\s+(?<p>{DayPart})\b)?", RegexOptions.IgnoreCase)]
    private static partial Regex NearDay();

    [GeneratedRegex($@"\b(?:(?:hari|on|next)\s+)?(?<d>senin|selasa|rabu|kamis|jum'?at|sabtu|minggu|ahad|monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b(?:\s+(?:depan|ini)\b)?(?:\s+(?<p>{DayPart})\b)?", RegexOptions.IgnoreCase)]
    private static partial Regex Weekday();

    [GeneratedRegex(@"\b(?:tgl\.?|tanggal|on)?\s*(?<d>\d{1,2})\s+(?<m>jan|feb|mar|apr|mei|may|jun|jul|agu|ags|aug|sep|okt|oct|nov|des|dec)[a-z]*\.?(?:\s+(?<y>\d{4}))?\b|\b(?<y>\d{4})-(?<m>\d{2})-(?<d>\d{2})\b|\b(?<d>\d{1,2})/(?<m>\d{1,2})(?:/(?<y>\d{2,4}))?\b|\b(?:tgl\.?|tanggal)\s*(?<d>\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex CalendarDate();

    [GeneratedRegex($@"(?:(?<=^|\s)(?<k>jam|pukul|pkl\.?|at|@)\s*)?(?<![\d.,:/-])(?<h>\d{{1,2}})(?:(?<s>[.:])(?<m>\d{{2}}))?(?:\s*(?<a>[ap]m)\b)?(?:\s*(?:-|–|sampai|sd|s/d|hingga|to|until)\s*(?:jam\s*|pukul\s*)?(?<h2>\d{{1,2}})(?:[.:](?<m2>\d{{2}}))?(?:\s*(?<a2>[ap]m)\b)?)?(?:\s+(?<p>{DayPart})\b)?(?![\d,]|[.:/-]\d|\s*(?:rb|ribu|jt|juta|kg|%))", RegexOptions.IgnoreCase)]
    private static partial Regex Clock();

    [GeneratedRegex(@"\b(?<start>mulai|start(?:ing)?|from|dari)\b|\b(?:sebelum|paling lambat|tenggat|deadline|due|before|by|sampai|hingga)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Role();

    [GeneratedRegex(@"^(?:pada|di|on|at|,|-|:)\s+|\s+(?:pada|di|on|at|,|-|:)$|\s{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex Leftover();

    /// <summary>Tugas yang ditulis di halaman kalender; tanpa tanggal berarti tanggal yang sedang dipilih.</summary>
    public static QuickTask TaskOn(string text, DateTime day, DateTime now)
    {
        if (day.Date == now.Date || Relative().IsMatch(text) || NearDay().IsMatch(text) || CalendarDate().IsMatch(text) || Weekday().IsMatch(text)) return Task(text, now) is { Start: null, Due: null } plain ? plain with { Due = day.Date, AllDay = true } : Task(text, now);
        var task = Task(text, day.Date.AddSeconds(-1));
        return task is { Start: null, Due: null } ? task with { Due = day.Date, AllDay = true } : task;
    }

    public static QuickTask Task(string text, DateTime now)
    {
        string original = text.Trim(), rest = original;

        if (Relative().Match(rest) is { Success: true } relative)
        {
            int n = int.Parse(relative.Groups["n"].Value);
            char unit = char.ToLowerInvariant(relative.Groups["u"].Value[0]);
            string word = relative.Groups["u"].Value.ToLowerInvariant();
            rest = Cut(rest, relative);
            if (word is "hari" or "minggu" || unit is 'd' or 'w')
                return Finish(null, now.Date.AddDays(n * (word == "minggu" || unit == 'w' ? 7 : 1)), true);
            var at = now.AddMinutes(word == "jam" || unit == 'h' ? n * 60 : n);
            return Finish(null, new DateTime(at.Year, at.Month, at.Day, at.Hour, at.Minute, 0), false);
        }

        DateTime? date = null;
        string part = "";
        if (NearDay().Match(rest) is { Success: true } near)
        {
            date = near.Groups["w"].Value.ToLowerInvariant() switch
            {
                "besok" or "tomorrow" => now.Date.AddDays(1),
                "lusa" => now.Date.AddDays(2),
                "minggu depan" or "next week" => now.Date.AddDays(7),
                "bulan depan" or "next month" => now.Date.AddMonths(1),
                _ => now.Date,
            };
            part = near.Groups["p"].Value;
            rest = Cut(rest, near);
        }
        else if (CalendarDate().Match(rest) is { Success: true } calendar && ReadDate(calendar, now) is { } found)
        {
            date = found;
            rest = Cut(rest, calendar);
        }
        else if (Weekday().Match(rest) is { Success: true } weekday)
        {
            int ahead = ((int)DayOf(weekday.Groups["d"].Value) - (int)now.DayOfWeek + 7) % 7;
            date = now.Date.AddDays(ahead == 0 ? 7 : ahead);
            part = weekday.Groups["p"].Value;
            rest = Cut(rest, weekday);
        }

        foreach (Match clock in Clock().Matches(rest))
        {
            string h = clock.Groups["h"].Value, minutes = clock.Groups["m"].Value;
            bool named = clock.Groups["k"].Success, half = clock.Groups["a"].Success || clock.Groups["a2"].Success;
            string own = clock.Groups["p"].Value;
            bool written = minutes.Length > 0 && (clock.Groups["s"].Value == ":" || h.Length == 2);
            if (!named && !half && own.Length == 0 && !written) continue; // "beli 2 buku" bukan jam
            if (int.Parse(h) > 24 || (minutes.Length > 0 && int.Parse(minutes) > 59)) continue;

            string words = own.Length > 0 ? own : part;
            string suffix = clock.Groups["a"].Success ? clock.Groups["a"].Value : clock.Groups["a2"].Value;
            bool vague = words.Length == 0 && suffix.Length == 0 && !(h.Length == 2 && minutes.Length > 0);
            var begin = At(date ?? now.Date, h, minutes, suffix, words, vague);
            if (date is null && begin <= now)
                begin = vague && begin.Hour is > 0 and < 12 && begin.AddHours(12) > now ? begin.AddHours(12) : begin.AddDays(1);

            DateTime? end = null;
            if (clock.Groups["h2"].Success && int.Parse(clock.Groups["h2"].Value) <= 24)
            {
                end = At(begin.Date, clock.Groups["h2"].Value, clock.Groups["m2"].Value, clock.Groups["a2"].Value, words, false);
                if (end <= begin) end = end.Value.AddHours(12) > begin && end.Value.Hour < 12 ? end.Value.AddHours(12) : end.Value.AddDays(1);
            }
            rest = Cut(rest, clock);
            if (end is not null) return Finish(begin, end, false);
            return Role().Match(rest) is { Success: true } role && role.Groups["start"].Success ? Finish(begin, null, false) : Finish(null, begin, false);
        }

        if (part.Length > 0 && date is not null)
        {
            int hour = Meaning(part) switch { 'p' => 8, 's' => 13, 'o' => 16, _ => 19 };
            return Finish(null, date.Value.AddHours(hour), false);
        }
        return date is null ? new(Capital(original)) : Finish(null, date, true);

        QuickTask Finish(DateTime? start, DateTime? due, bool allDay)
        {
            string title = Role().Replace(rest, " ");
            for (string before = ""; before != title;) { before = title; title = Leftover().Replace(title, " ").Trim(); }
            return title.Length == 0 ? new(Capital(original)) : new(Capital(title), start, due, allDay);
        }
    }

    [GeneratedRegex(@"\b(?:setiap|tiap|every)\s+(?:hari|day)\b\s*(?:jam|pukul|at)?\s*(?<h>\d{1,2})(?:[.:](?<m>\d{2}))?\s*(?<a>[ap]m)?|\b(?:setiap|tiap|every)\s*(?<n>\d{1,3})?\s*(?<u>menit|mnt|jam|hari|minutes?|mins?|hours?|days?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Repeat();

    /// <returns>Null bila kalimatnya tidak memuat jarak pengulangan.</returns>
    public static QuickReminder? Reminder(string text)
    {
        if (Repeat().Match(text) is not { Success: true } match) return null;
        string title = Leftover().Replace(Cut(text, match), " ").Trim();
        if (title.Length == 0) return null;
        title = Capital(title);
        if (match.Groups["h"].Success)
        {
            var at = At(DateTime.UnixEpoch, match.Groups["h"].Value, match.Groups["m"].Value, match.Groups["a"].Value, "", false);
            return int.Parse(match.Groups["h"].Value) > 24 ? null : new(title, 0, TimeOnly.FromDateTime(at));
        }
        int n = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 1;
        string unit = match.Groups["u"].Value.ToLowerInvariant();
        int minutes = n * (unit is "hari" || unit[0] == 'd' ? 1440 : unit is "jam" || unit[0] == 'h' ? 60 : 1);
        return minutes is < 1 or > 1440 * 30 ? null : new(title, minutes, null);
    }

    [GeneratedRegex(@"(?<![\w.,])(?<sign>[+-])?\s*(?<rp>rp\.?\s*|\$\s*)?(?<v>\d{1,3}(?:[.,]\d{3})+(?!\d)|\d+(?:[.,]\d{1,2})?)\s*(?<x>rb|ribu|k|jt|juta|miliar|milyar)?(?![\w])", RegexOptions.IgnoreCase)]
    private static partial Regex Amount();

    [GeneratedRegex(@"(?<=^|\s)#(?<c>[\p{L}\p{N}_-]+)")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\b(gaji|bonus|honor|upah|terima|diterima|dapat|pemasukan|masuk|jual|salary|income|received|refund|cashback)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Income();

    private static readonly (string Category, string Words)[] Categories =
    [
        ("Gaji", "gaji|bonus|honor|upah|salary"),
        ("Makan", "makan|minum|kopi|sarapan|jajan|bakso|nasi|ayam|warteg|resto|gofood|grabfood|lunch|dinner|breakfast|coffee|food"),
        ("Transportasi", "bensin|pertalite|pertamax|ojek|ojol|gojek|grab|taksi|parkir|tol|kereta|krl|mrt|bus|tiket|pesawat|fuel|taxi|train|parking"),
        ("Tagihan", "listrik|pln|air|pdam|internet|wifi|pulsa|kuota|kos|sewa|kontrakan|bpjs|cicilan|pajak|rent|bill|electricity"),
        ("Belanja", "belanja|baju|sepatu|shopee|tokopedia|lazada|minimarket|indomaret|alfamart|sabun|groceries|shopping|clothes"),
        ("Kesehatan", "obat|dokter|apotek|vitamin|klinik|rumah sakit|medicine|doctor"),
        ("Hiburan", "film|bioskop|game|netflix|spotify|konser|buku|movie|book"),
    ];

    /// <summary>Contoh: "kopi 25rb", "+5jt gaji", "makan siang 32.000 #kantor". Pengeluaran bernilai negatif.</summary>
    public static QuickMoney? Money(string text)
    {
        var amounts = Amount().Matches(text).Where(m => Value(m) > 0).ToList();
        // "2 kopi 50rb": angka dengan satuan uang lebih meyakinkan daripada jumlah barang.
        var match = amounts.FirstOrDefault(m => m.Groups["x"].Success || m.Groups["rp"].Success || m.Groups["sign"].Success)
            ?? amounts.OrderByDescending(Value).FirstOrDefault();
        if (match is null) return null;

        string rest = text.Remove(match.Index, match.Length).Insert(match.Index, " ");
        string category = "";
        if (Tag().Match(rest) is { Success: true } tag)
        {
            category = Capital(tag.Groups["c"].Value);
            rest = Cut(rest, tag);
        }
        string note = Capital(Leftover().Replace(rest, " ").Trim());
        if (category.Length == 0)
            category = Categories.FirstOrDefault(c => Regex.IsMatch(rest, $@"\b(?:{c.Words})\b", RegexOptions.IgnoreCase)).Category ?? "Lainnya";
        string sign = match.Groups["sign"].Value;
        bool income = sign == "+" || (sign.Length == 0 && Income().IsMatch(rest));
        return new(income ? Value(match) : -Value(match), category, note);

        static decimal Value(Match m)
        {
            string v = m.Groups["v"].Value;
            bool grouped = Regex.IsMatch(v, @"^\d{1,3}(?:[.,]\d{3})+$");
            if (!decimal.TryParse(grouped ? Regex.Replace(v, "[.,]", "") : v.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value)) return 0;
            value *= m.Groups["x"].Value.ToLowerInvariant() switch { "rb" or "ribu" or "k" => 1_000, "jt" or "juta" => 1_000_000, "miliar" or "milyar" => 1_000_000_000, _ => 1 };
            return value <= 1_000_000_000_000 ? value : 0;
        }
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], Culture) + text[1..];
    private static string Cut(string text, Match match) => text.Remove(match.Index, match.Length).Insert(match.Index, " ");

    private static DateTime At(DateTime day, string hour, string minute, string half, string part, bool vague)
    {
        int h = int.Parse(hour), m = minute.Length > 0 ? int.Parse(minute) : 0;
        char meaning = part.Length > 0 ? Meaning(part) : ' ';
        if (half.Length > 0) h = h % 12 + (half[0] is 'p' or 'P' ? 12 : 0);
        else if (meaning == 'm') h = h == 12 ? 24 : h is >= 5 and < 12 ? h + 12 : h;
        else if ((meaning == 's' && h is >= 1 and <= 4) || (meaning == 'o' && h < 12)) h += 12;
        else if (vague && h is >= 1 and <= 5) h += 12; // "jam 3" tanpa keterangan hampir selalu berarti sore
        return day.Date.AddHours(h).AddMinutes(Math.Min(m, 59));
    }

    // p = pagi, s = siang, o = sore, m = malam
    private static char Meaning(string part) => part.ToLowerInvariant() switch
    {
        "pagi" or "morning" => 'p',
        "siang" => 's',
        "sore" or "afternoon" => 'o',
        _ => 'm',
    };

    private static DayOfWeek DayOf(string name) => name.ToLowerInvariant()[..3] switch
    {
        "sen" or "mon" => DayOfWeek.Monday,
        "sel" or "tue" => DayOfWeek.Tuesday,
        "rab" or "wed" => DayOfWeek.Wednesday,
        "kam" or "thu" => DayOfWeek.Thursday,
        "jum" or "fri" => DayOfWeek.Friday,
        "sab" or "sat" => DayOfWeek.Saturday,
        _ => DayOfWeek.Sunday,
    };

    private static DateTime? ReadDate(Match match, DateTime now)
    {
        int day = int.Parse(match.Groups["d"].Value), month = now.Month, year = now.Year;
        string name = match.Groups["m"].Value.ToLowerInvariant();
        if (name.Length > 0 && !int.TryParse(name, out month))
            month = name switch { "jan" => 1, "feb" => 2, "mar" => 3, "apr" => 4, "mei" or "may" => 5, "jun" => 6, "jul" => 7, "agu" or "ags" or "aug" => 8, "sep" => 9, "okt" or "oct" => 10, "nov" => 11, _ => 12 };
        if (match.Groups["y"].Success) year = int.Parse(match.Groups["y"].Value) is var y && y < 100 ? 2000 + y : y;
        if (month is < 1 or > 12 || year is < 1 or > 9998 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        var date = new DateTime(year, month, day);
        if (match.Groups["y"].Success || date >= now.Date) return date;
        // Tanpa tahun: tanggal yang sudah lewat berarti yang berikutnya.
        return name.Length > 0 ? date.AddYears(1) : date.AddMonths(1);
    }
}
