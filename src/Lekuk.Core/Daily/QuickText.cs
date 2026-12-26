using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Lekuk.Core.Daily;

public sealed record QuickTask(string Title, DateTime? Start = null, DateTime? Due = null, bool AllDay = false, Repeat? Repeat = null)
{
    public DateTime? When => Start ?? Due;
}

public sealed record QuickReminder(string Text, int EveryMinutes, TimeOnly? At, Repeat? Repeat = null);
public sealed record QuickMoney(decimal Amount, string Category, string Note);

/// <summary>Membaca jadwal, pengulangan, dan uang dari kalimat biasa dalam bahasa tampilan atau bahasa Inggris.</summary>
public static class QuickText
{
    private static QuickGrammar? _grammar;

    private static QuickGrammar Grammar =>
        _grammar is { } g && g.Code == Current.Code && g.Culture.Name == Culture.Name ? g : _grammar = new(QuickWords.For(Current.Code), Current.Code, Culture);

    /// <summary>Kata untuk menulis waktu mulai yang bisa dibaca kembali.</summary>
    public static string StartWord => Grammar.StartWord;

    /// <summary>Tugas yang ditulis di halaman kalender; tanpa tanggal berarti tanggal yang sedang dipilih.</summary>
    public static QuickTask TaskOn(string text, DateTime day, DateTime now)
    {
        if (day.Date != now.Date && !Grammar.HasDate(text) && Grammar.Repeats(text)) return Task(text, day.Date);
        if (day.Date == now.Date || Grammar.HasDate(text)) return Task(text, now) is { Start: null, Due: null } plain ? plain with { Due = day.Date, AllDay = true } : Task(text, now);
        var task = Task(text, day.Date.AddSeconds(-1));
        return task is { Start: null, Due: null } ? task with { Due = day.Date, AllDay = true } : task;
    }

    /// <summary>Contoh: "rapat besok jam 10 sampai 11", "bayar pajak 28 des", "angkat jemuran 10 menit lagi", "buang sampah setiap senin dan kamis".</summary>
    public static QuickTask Task(string text, DateTime now) => Grammar.Task(text, now);

    /// <summary>Contoh: "minum obat setiap 2 jam", "jurnal setiap hari 21.00", "senam setiap jumat jam 6".</summary>
    /// <returns>Null bila kalimatnya tidak memuat jarak pengulangan.</returns>
    public static QuickReminder? Reminder(string text) => Grammar.Reminder(text);

    /// <summary>Contoh: "kopi 25rb", "+5jt gaji", "makan siang 32.000 #kantor". Pengeluaran bernilai negatif.</summary>
    public static QuickMoney? Money(string text) => Grammar.Money(text);
}

/// <summary>Aturan baca yang disusun dari kata-kata satu bahasa.</summary>
public sealed class QuickGrammar
{
    // Bekas waktu yang sudah dibaca. Kata seperti "pada" atau "sebelum" hanya dibuang bila menempel di sini.
    private const char Mark = '\u0001';
    private const string Start = @"(?<!\w)", End = @"(?!\w)", Never = "(?!)";

    private readonly Regex _relative, _near, _calendar, _weekday, _clock, _moment, _lead, _tail, _begin, _daily, _every, _onDays, _workdays, _monthly, _yearly, _bareHour, _amount, _income;
    private readonly (string Name, Regex Words)[] _categories;
    private readonly (Regex Phrase, int Minutes)[] _spans;
    private readonly (Regex Phrase, int Hour)[] _moments;
    private readonly bool _monthFirst;

    public string Code { get; }
    public CultureInfo Culture { get; }
    public string StartWord { get; }

    public QuickGrammar(QuickWords w, string code, CultureInfo culture)
    {
        (Code, Culture, StartWord) = (code, culture, w.StartText);
        _monthFirst = culture.DateTimeFormat.ShortDatePattern.StartsWith('M');

        string part = $"(?:(?<mo>{Any(w.Morning)})|(?<no>{Any(w.Noon)})|(?<af>{Any(w.Afternoon)})|(?<ni>{Any(w.Night)}))";
        string link = $@"(?:{Any(w.PartLink)}\s+)?";
        string after = $@"(?:\s+{link}{part})?";
        string before = w.PartFirst ? $@"(?:{part}\s+{link})?" : "";
        string unit = $"(?:(?<um>{Any(w.Minute)})|(?<uh>{Any(w.Hour)})|(?<ud>{Any(w.Day)})|(?<uw>{Any(w.Week)}))";
        string spans = Any(w.Spans.Keys), length = $@"(?:(?<n>\d{{1,3}})\s*{unit}|(?<sp>{spans}))";
        string near = $"(?:(?<today>{Any(w.Today)})|(?<tomorrow>{Any(w.Tomorrow)})|(?<later>{Any(w.AfterTomorrow)})|(?<week>{Any(w.NextWeek)})|(?<month>{Any(w.NextMonth)}))";
        string months = "(?:" + string.Join('|', w.Months.Select((m, i) => $"(?<m{i + 1}>{Longest(m)})")) + ")";
        string days = "(?:" + string.Join('|', w.Weekdays.Select((d, i) => $"(?<d{i + 1}>{Longest(d)})")) + ")";
        string dateLink = $@"(?:{Any(w.DateLink)}\s+)?", dateLead = $@"(?:{Any(w.DateLead)}\s+)?";
        string at = Any(w.At), to = Any(w.To), range = $@"\s*(?:[-–—]|{to})\s*";

        // Regex yang tidak membedakan huruf besar mengikuti budaya saat dibuat, dan huruf i di Turki punya aturannya sendiri.
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            _relative = New($@"{Start}(?:{Any(w.In)}\s+)?{length}\s+{Any(w.Later)}{End}|{Start}{Any(w.In)}\s+{length}{End}");
            _near = New($@"{Start}(?:{before}{near}{after}|{string.Join('|', w.ThisPart.Select(t => t.Replace("{p}", part)).DefaultIfEmpty(Never))}|(?<ni>{Any(w.Tonight)})){End}");
            _weekday = New($@"{Start}(?:{before}(?:{Any(w.DayLead)}\s+)*(?:(?<eve>{Any(w.Eve)})\s+)?{days}(?:\s+{Any(w.DayTail)})?{after}){End}");
            _calendar = New(string.Join('|',
            [
                $@"{Start}{dateLead}(?<d>\d{{1,2}})(?:st|nd|rd|th|\.)?\s+{dateLink}{months}\.?(?:,?\s+{dateLink}(?<y>\d{{4}}))?{End}",
                w.MonthFirst ? $@"{Start}{dateLead}{months}\.?\s+(?<d>\d{{1,2}})(?:st|nd|rd|th)?(?:,?\s+(?<y>\d{{4}}))?(?![\w%]|[.:]\d)" : Never,
                $@"{Start}(?<y>\d{{4}})-(?<b>\d{{1,2}})-(?<d>\d{{1,2}}){End}",
                @"(?<![\w/])(?<a>\d{1,2})/(?<b>\d{1,2})(?:/(?<y>\d{4}|\d{2}))?(?![\w/])",
                @"(?<![\w.,])(?<d>\d{1,2})\.(?<b>\d{1,2})\.(?<y>\d{4}|\d{2})(?![\w.])",
                w.DotDates ? @"(?<![\w.,])(?<d>\d{1,2})\.(?<b>0?[1-9]|1[0-2])\.?(?![\w.,])" : Never,
                .. w.DayNumber.Select(t => Start + t.Replace("{d}", @"(?<d>\d{1,2})") + End),
            ]));

            string separator = w.ClockSeparator.Length > 0 ? Any(w.ClockSeparator) : "[.:]";
            string Hour(string i) => $@"(?<h{i}>\d{{1,2}})(?:(?<s{i}>{separator})(?<t{i}>\d{{2}}))?(?:\s*(?:(?<am{i}>{Any(w.Am)})|(?<pm{i}>{Any(w.Pm)})){End})?(?:\s*(?:(?<mark>{Any(w.ClockMark)})|{Any(w.ClockTail)}){End})?";
            _clock = New($@"(?:{Start}(?<lead>{Any(w.RangeLead)})\s+)?{(w.PartFirst ? $@"(?:{Start}{part}\s+{link})?" : "")}(?:(?<=^|[\s{Mark}])(?<k>{at})\s*)?(?:(?<ht>{Any(w.HalfTo)})\s+|(?<hp>{Any(w.HalfPast)})\s+)?"
                + $@"(?<![\d.,:/-]|\p{{L}}){Hour("")}(?:\s+(?<ha>{Any(w.HalfAfter)}){End})?(?:{range}(?:{at}\s*)?{Hour("2")})?(?:\s+{link}{part}{End})?"
                + $@"(?![\d,]|[.:/-]\d|\s*(?:{Any(w.Thousand)}|{Any(w.Million)}|kg|g|km|m|cm|ml|l|x|%){End})");
            _moment = New($@"{Start}(?:{at}\s+)?{Any(w.Moments.Keys)}{End}");
            _moments = [.. w.Moments.Select(x => (New($"{x.Key}$"), x.Value))];
            _spans = [.. w.Spans.Select(x => (New($"^(?:{x.Key})$"), x.Value))];

            _lead = New($@"{Start}(?:(?<start>{Any(w.From.Concat(w.Begin))})|{Any(w.By)}|{to}|{Any(w.Loose)}|{Any(w.RangeLead)})\s*(?={Mark})");
            _tail = New($@"(?<={Mark}\s*)(?:(?<start>{Any(w.FromAfter)})|{Any(w.ByAfter)}){End}");
            _begin = New($@"^\s*{Any(w.Begin)}{End}");
            _daily = New($@"{Start}(?:{Any(w.Daily)}|{Any(w.Every)}\s+{part}){End}");
            _every = New($@"{Start}(?:{Any(w.Every)}\s+(?:(?:(?<n>\d{{1,3}})\s*)?{unit}|(?<sp>{spans}))(?:\s+{Any(w.EveryTail)})?|{length}\s+{Any(w.EveryTail)}){End}");
            string and = Any(w.And), again = $"(?:{Any(w.Every)}|{Any(w.Weekly)})", dayLead = $@"(?:{Any(w.DayLead)}\s+)*";
            string dayNumber = "(?:" + string.Join('|', w.DayNumber.Select(t => t.Replace("{d}", @"(?<d>\d{1,2})")).DefaultIfEmpty(Never)) + ")";
            _onDays = New($@"{Start}{again}\s+{dayLead}{days}(?:(?:\s*[,&/]\s*(?:{and}\s+)?|\s+{and}\s+)(?:{again}\s+)?{dayLead}{days})*{after}{End}");
            _workdays = New($@"{Start}{again}\s+{Any(w.Workday)}{after}{End}");
            _monthly = New($@"{Start}(?:{Any(w.Monthly)}(?:,?\s+(?:{Any(w.Loose)}\s+)?{dayNumber})?|{Any(w.Every)}\s+{dayNumber}|{dayNumber}\s+{dateLink}{Any(w.Monthly)}){after}{End}");
            _yearly = New($@"{Start}{Any(w.Yearly)}{End}");
            _bareHour = New($@"{Mark}\s*(?<h>\d{{1,2}})(?![\w.:,/-])");

            // Rusia dan Polandia memisahkan ribuan dengan spasi.
            string group = char.IsWhiteSpace(culture.NumberFormat.NumberGroupSeparator.FirstOrDefault()) ? @"[.,'’\s]" : @"[.,'’\u00A0\u202F]";
            string currency = $@"(?:\p{{Sc}}|r\$|rm|zł|tl|rp\.?|{Any(w.Currency)})";
            _amount = New($@"(?<![\w.,])(?<sign>[+\-−])?\s*(?:(?<cur>{currency})\s*)?(?<v>\d{{1,3}}(?<g>{group})\d{{3}}(?:\k<g>\d{{3}})*(?:[.,]\d{{1,2}})?(?!\d)|\d+(?:[.,]\d{{1,2}})?(?!\d))"
                + $@"(?:\s*(?:(?<x3>{Any(w.Thousand)})|(?<x6>{Any(w.Million)})|(?<x9>{Any(w.Billion)})))?(?:\s*(?<cur>{currency}))?{End}");
            MoneyLink = New($@"{Start}{Any(w.MoneyLink)}\s*(?={Mark})|(?<={Mark}\s*){Any(w.MoneyLink)}{End}");
            _income = New($@"{Start}{Any(w.Income)}{End}");
            _categories = [.. w.Categories.Select(c => (c.Key, New($@"{Start}{Any(c.Value)}{End}")))];
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    private Regex MoneyLink { get; }

    private static Regex New(string pattern) => new(pattern, RegexOptions.IgnoreCase);

    /// <summary>Pilihan terpanjang lebih dulu; daftar kosong menjadi pola yang tidak pernah cocok.</summary>
    private static string Any(IEnumerable<string> words) => words.OrderByDescending(x => x.Length).ToArray() is { Length: > 0 } all ? "(?:" + string.Join('|', all) + ")" : Never;
    private static string Longest(string alternatives) => Any(alternatives.Split('|'));

    public bool HasDate(string text) => Prepare(text) is var t && (_relative.IsMatch(t) || _near.IsMatch(t) || _calendar.IsMatch(t) || _weekday.IsMatch(t));

    /// <summary>Kalimatnya memuat pengulangan yang bisa dipakai tugas.</summary>
    public bool Repeats(string text) => FindRepeat(Prepare(text), true) is not null;

    public QuickTask Task(string text, DateTime now)
    {
        string original = Prepare(text).Trim();
        if (FindRepeat(original, true) is not { } found) return Plain(original, original, now, null, ' ');

        // Jamnya dibaca seperti pada hari biasa: "setiap senin jam 9" berarti pagi, walau sekarang sudah siang.
        var plain = Plain(original, found.Left, now, now.Date, found.Part);
        if (plain.Title == Capital(original)) return plain; // hanya jadwal, tanpa judul
        if (plain.When is not { } when) (when, plain) = (now.Date, plain with { Due = now.Date, AllDay = true });
        // Yang pertama: hari yang cocok mulai dari tanggal yang ditulis, dan jamnya belum lewat.
        var from = plain.AllDay || when.Date > now.Date ? when.Date.AddTicks(-1) : now;
        var first = found.Rule.Next(when, from);
        var shift = first - when;
        return plain with { Start = plain.Start + shift, Due = plain.Due + shift, Repeat = found.Rule.From(first) };
    }

    /// <param name="original">Kalimat utuh, dipakai sebagai judul bila tidak ada sisa selain jadwalnya.</param>
    /// <param name="day">Hari untuk jam yang ditulis tanpa tanggal; null berarti hari terdekat yang jamnya belum lewat.</param>
    /// <param name="part">Bagian hari yang sudah terbaca di luar <paramref name="rest"/>.</param>
    private QuickTask Plain(string original, string rest, DateTime now, DateTime? day, char part)
    {
        if (_relative.Match(rest) is { Success: true } relative)
        {
            int minutes = Minutes(relative);
            rest = Cut(rest, relative);
            if (minutes % 1440 == 0) return Finish(null, now.Date.AddMinutes(minutes), true);
            var at = now.AddMinutes(minutes);
            return Finish(null, new DateTime(at.Year, at.Month, at.Day, at.Hour, at.Minute, 0), false);
        }

        DateTime? date = null;
        if (_near.Match(rest) is { Success: true } near)
        {
            bool Has(string name) => near.Groups[name].Success;
            date = Has("tomorrow") ? now.Date.AddDays(1) : Has("later") ? now.Date.AddDays(2) : Has("week") ? now.Date.AddDays(7) : Has("month") ? now.Date.AddMonths(1) : now.Date;
            if (PartOf(near) is not ' ' and var nearPart) part = nearPart;
            rest = Cut(rest, near);
        }
        else if (_calendar.Matches(rest).Select(m => (Match: m, Date: ReadDate(m, now))).FirstOrDefault(x => x.Date is not null) is { Date: not null } calendar)
        {
            date = calendar.Date;
            rest = Cut(rest, calendar.Match);
        }
        else if (_weekday.Match(rest) is { Success: true } weekday)
        {
            int ahead = (Number(weekday, "d", 7) % 7 - (int)now.DayOfWeek + 7) % 7;
            if (PartOf(weekday) is not ' ' and var weekdayPart) part = weekdayPart;
            if (weekday.Groups["eve"].Success) (ahead, part) = ((ahead + 6) % 7, 'n');
            else if (ahead == 0) ahead = 7;
            date = now.Date.AddDays(ahead);
            rest = Cut(rest, weekday);
        }

        date ??= day;
        if (FindClock(rest, date, part, now) is { } clock)
        {
            rest = clock.Text;
            if (clock.End is not null) return Finish(clock.Begin, clock.End, false);
            string title = Clean(rest, out bool starts);
            return starts ? Done(title, clock.Begin, null, false) : Done(title, null, clock.Begin, false);
        }
        if (part != ' ' && date is not null) return Finish(null, date.Value.AddHours(HourOf(part)), false);
        return date is null ? new(Capital(original)) : Finish(null, date, true);

        QuickTask Finish(DateTime? start, DateTime? due, bool allDay) => Done(Clean(rest, out _), start, due, allDay);
        QuickTask Done(string title, DateTime? start, DateTime? due, bool allDay) => title.Length == 0 ? new(Capital(original)) : new(Capital(title), start, due, allDay);
    }

    /// <summary>Pengulangan menurut kalender.</summary>
    /// <param name="tasks">Termasuk setiap hari, setiap beberapa hari, dan setiap tahun; di pengingat ketiganya dibaca dengan cara lain.</param>
    private (Repeat Rule, string Left, char Part)? FindRepeat(string text, bool tasks)
    {
        if (_workdays.Match(text) is { Success: true } work) return Found(new(RepeatUnit.Week, 1, Repeat.Workdays), work);
        var every = _every.Match(text);
        // "setiap minggu" berarti sepekan sekali, sedangkan "setiap hari minggu" berarti hari Minggu.
        if (_onDays.Match(text) is { Success: true } days && !(every.Success && every.Groups["uw"].Success && every.Index == days.Index && every.Length >= days.Length))
            return Found(new(RepeatUnit.Week, 1, Enumerable.Range(1, 7).Where(i => days.Groups["d" + i].Success).Sum(i => 1 << i % 7)), days);
        if (_monthly.Match(text) is { Success: true } month && (!month.Groups["d"].Success || int.Parse(month.Groups["d"].Value) is >= 1 and <= 31))
            return Found(new(RepeatUnit.Month, 1, 0, month.Groups["d"].Success ? int.Parse(month.Groups["d"].Value) : 0), month);
        if (!tasks) return null;
        if (_yearly.Match(text) is { Success: true } year) return Found(new(RepeatUnit.Month, 12), year);
        if (_daily.Match(text) is { Success: true } daily) return Found(new(RepeatUnit.Day), daily);
        if (!every.Success || Minutes(every) is var minutes && (minutes % 1440 != 0 || minutes > 1440 * 120)) return null;
        return Found(minutes % 10080 == 0 && !every.Groups["ud"].Success ? new(RepeatUnit.Week, minutes / 10080) : new(RepeatUnit.Day, minutes / 1440), every);

        (Repeat, string, char)? Found(Repeat rule, Match match) => (rule, Cut(text, match), PartOf(match));
    }

    public QuickReminder? Reminder(string text)
    {
        text = Prepare(text);
        var repeat = FindRepeat(text, false);
        var daily = _daily.Match(text);
        if (repeat is not null || daily.Success)
        {
            string rest = repeat?.Left ?? Cut(text, daily);
            char part = repeat?.Part ?? PartOf(daily);
            DateTime? at = null;
            if (FindClock(rest, DateTime.UnixEpoch, part, DateTime.UnixEpoch) is { } clock) (at, rest) = (clock.Begin, clock.Text);
            else if (_bareHour.Match(rest) is { Success: true } bare && int.Parse(bare.Groups["h"].Value) <= 24)
                (at, rest) = (At(DateTime.UnixEpoch, int.Parse(bare.Groups["h"].Value), 0, ' ', part, part == ' '), Cut(rest, bare));
            else if (part != ' ') at = DateTime.UnixEpoch.AddHours(HourOf(part));
            string title = Capital(Clean(rest, out _));
            if (title.Length > 0 && repeat is { Rule: var rule }) return new(title, 0, TimeOnly.FromDateTime(at ?? DateTime.UnixEpoch.AddHours(HourOf('m'))), rule);
            return title.Length == 0 ? null : at is { } time ? new(title, 0, TimeOnly.FromDateTime(time)) : new(title, 1440, null);
        }
        if (_every.Match(text) is not { Success: true } match) return null;
        string what = Capital(Clean(Cut(text, match), out _));
        int minutes = Minutes(match);
        return what.Length == 0 || minutes is < 1 or > 1440 * 30 ? null : new(what, minutes, null);
    }

    public QuickMoney? Money(string text)
    {
        text = Prepare(text).Replace('٫', '.').Replace('٬', ',');
        var amounts = _amount.Matches(text).Where(m => Value(m) > 0).ToList();
        // "2 kopi 50rb": angka dengan satuan uang lebih meyakinkan daripada jumlah barang.
        var match = amounts.FirstOrDefault(m => new[] { "x3", "x6", "x9", "cur", "sign" }.Any(g => m.Groups[g].Success)) ?? amounts.OrderByDescending(Value).FirstOrDefault();
        if (match is null) return null;

        string rest = Cut(text, match), category = "";
        if (Regex.Match(rest, @"(?<=^|\s)#([\p{L}\p{N}_-]+)") is { Success: true } tag)
        {
            category = Capital(tag.Groups[1].Value);
            rest = Cut(rest, tag);
        }
        string words = rest;
        if (category.Length == 0) category = _categories.FirstOrDefault(c => c.Words.IsMatch(words)).Name ?? "Lainnya";
        string sign = match.Groups["sign"].Value, note = Capital(Tidy(MoneyLink.Replace(rest, "")));
        bool income = sign == "+" || (sign.Length == 0 && _income.IsMatch(rest));
        return new(income ? Value(match) : -Value(match), category, note);

        static decimal Value(Match m)
        {
            string v = m.Groups["v"].Value;
            if (m.Groups["g"].Success)
            {
                int cut = v.LastIndexOfAny(['.', ',']); // pecahan setelah pemisah ribuan: "1.250,50"
                string whole = cut > 0 && v.Length - cut - 1 < 3 ? v[..cut] : v;
                v = string.Concat(whole.Where(char.IsAsciiDigit)) + (whole.Length < v.Length ? "." + v[(cut + 1)..] : "");
            }
            if (!decimal.TryParse(v.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value)) return 0;
            value *= m.Groups["x3"].Success ? 1_000 : m.Groups["x6"].Success ? 1_000_000 : m.Groups["x9"].Success ? 1_000_000_000 : 1;
            return value <= 1_000_000_000_000 ? value : 0;
        }
    }

    private (DateTime Begin, DateTime? End, string Text)? FindClock(string rest, DateTime? date, char part, DateTime now)
    {
        foreach (Match clock in _clock.Matches(rest))
        {
            bool Has(string name) => clock.Groups[name].Success;
            int Read(string name) => Has(name) ? int.Parse(clock.Groups[name].Value) : 0;
            char Half(string i) => Has("am" + i) ? 'a' : Has("pm" + i) ? 'p' : ' ';

            bool ranged = Has("h2") && Read("h2") <= 24 && Read("t2") <= 59, half = Has("ht") || Has("hp") || Has("ha");
            char own = PartOf(clock), suffix = Half("") != ' ' ? Half("") : Half("2");
            bool written = Has("t") && (clock.Groups["s"].Value != "." || clock.Groups["h"].Length == 2);
            if (!Has("k") && !Has("mark") && !half && !(Has("lead") && ranged) && suffix == ' ' && own == ' ' && !written) continue; // "beli 2 buku" bukan jam
            if (Read("h") > 24 || Read("t") > 59) continue;

            char words = own != ' ' ? own : part;
            bool vague = words == ' ' && suffix == ' ' && !(clock.Groups["h"].Length == 2 && Has("t"));
            var begin = At(date ?? now.Date, Read("h"), Read("t"), suffix, words, vague);
            if (Has("ht")) begin = begin.AddMinutes(-30);
            else if (half) begin = begin.AddMinutes(30);
            if (date is null && begin <= now)
                begin = vague && begin.Hour is > 0 and < 12 && begin.AddHours(12) > now ? begin.AddHours(12) : begin.AddDays(1);

            DateTime? end = null;
            if (ranged)
            {
                end = At(begin.Date, Read("h2"), Read("t2"), Half("2"), words, false);
                if (end <= begin) end = end.Value.AddHours(12) > begin && end.Value.Hour < 12 ? end.Value.AddHours(12) : end.Value.AddDays(1);
            }
            // Kata seperti "de" atau "from" hanya bagian dari jamnya bila yang ditulis rentang.
            int from = Has("lead") && !ranged ? clock.Groups["lead"].Index + clock.Groups["lead"].Length : clock.Index;
            return (begin, end, Cut(rest, from, clock.Index + clock.Length - from));
        }
        if (_moment.Match(rest) is { Success: true } moment)
        {
            var at = (date ?? now.Date).AddHours(_moments.First(m => m.Phrase.IsMatch(moment.Value)).Hour);
            return (date is null && at <= now ? at.AddDays(1) : at, null, Cut(rest, moment));
        }
        return null;
    }

    private int Minutes(Match match)
    {
        if (match.Groups["sp"].Success) return _spans.First(s => s.Phrase.IsMatch(match.Groups["sp"].Value)).Minutes;
        int n = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 1;
        return n * (match.Groups["uw"].Success ? 10080 : match.Groups["ud"].Success ? 1440 : match.Groups["uh"].Success ? 60 : 1);
    }

    /// <summary>Membuang kata yang menempel pada waktu yang sudah dibaca, lalu merapikan sisanya.</summary>
    private string Clean(string text, out bool starts)
    {
        bool found = _begin.IsMatch(text);
        if (found) text = _begin.Replace(text, "");
        for (string before = ""; before != text;)
        {
            before = text;
            text = _tail.Replace(_lead.Replace(text, Note), Note);
        }
        starts = found;
        return Tidy(text);

        string Note(Match m)
        {
            found |= m.Groups["start"].Success;
            return "";
        }
    }

    private static string Tidy(string text) => Regex.Replace(text.Replace(Mark, ' '), @"\s{2,}", " ").Trim(' ', ',', '-', '–', ':', ';', '،');

    /// <summary>Angka dari aksara lain dibaca sebagai angka biasa; tanda kendali dibuang.</summary>
    private static string Prepare(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (char c in text)
            clean.Append(char.IsControl(c) ? ' ' : c > 127 && char.IsDigit(c) ? (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)) : c);
        return clean.ToString();
    }

    private string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], Culture) + text[1..];
    private static string Cut(string text, Match match) => Cut(text, match.Index, match.Length);
    private static string Cut(string text, int index, int length) => text.Remove(index, length).Insert(index, $" {Mark} ");

    // m = pagi, s = siang, a = sore, n = malam
    private static char PartOf(Match m) => m.Groups["mo"].Success ? 'm' : m.Groups["no"].Success ? 's' : m.Groups["af"].Success ? 'a' : m.Groups["ni"].Success ? 'n' : ' ';
    private static int HourOf(char part) => part switch { 'm' => 8, 's' => 13, 'a' => 16, _ => 19 };
    private static int Number(Match m, string prefix, int count) => Enumerable.Range(1, count).FirstOrDefault(i => m.Groups[prefix + i].Success);

    private static DateTime At(DateTime day, int h, int m, char half, char part, bool vague)
    {
        if (half != ' ') h = h % 12 + (half == 'p' ? 12 : 0);
        else if (part == 'n') h = h == 12 ? 24 : h is >= 5 and < 12 ? h + 12 : h;
        else if ((part == 's' && h is >= 1 and <= 4) || (part == 'a' && h < 12)) h += 12;
        else if (vague && h is >= 1 and <= 5) h += 12; // "jam 3" tanpa keterangan hampir selalu berarti sore
        return day.Date.AddHours(h).AddMinutes(m);
    }

    private DateTime? ReadDate(Match match, DateTime now)
    {
        int Read(string name) => int.Parse(match.Groups[name].Value);
        int day, month = now.Month, year = now.Year;
        bool named = Number(match, "m", 12) is > 0 and var number, dated = match.Groups["y"].Success;
        if (named) (day, month) = (Read("d"), Number(match, "m", 12));
        else if (match.Groups["a"].Success)
        {
            (day, month) = _monthFirst ? (Read("b"), Read("a")) : (Read("a"), Read("b"));
            if (month > 12 && day <= 12) (day, month) = (month, day);
        }
        else (day, month) = (Read("d"), match.Groups["b"].Success ? Read("b") : month);
        if (dated) year = Read("y") is var y && y < 100 ? 2000 + y : y;
        if (month is < 1 or > 12 || year is < 1 or > 9998 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        var date = new DateTime(year, month, day);
        if (dated || date >= now.Date) return date;
        // Tanpa tahun: tanggal yang sudah lewat berarti yang berikutnya.
        return named || match.Groups["b"].Success ? date.AddYears(1) : date.AddMonths(1);
    }
}
