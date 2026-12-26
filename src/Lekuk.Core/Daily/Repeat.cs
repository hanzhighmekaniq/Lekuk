namespace Lekuk.Core.Daily;

public enum RepeatUnit { Day, Week, Month }

/// <summary>Aturan pengulangan menurut kalender, misalnya setiap Senin dan Kamis atau setiap tanggal 5.</summary>
/// <param name="Every">Jaraknya: 2 dengan satuan pekan berarti dua pekan sekali.</param>
/// <param name="Days">Hari dalam sepekan sebagai bit, mulai Minggu; 0 berarti sama dengan hari pertamanya.</param>
/// <param name="Date">Tanggal dalam sebulan; 0 berarti sama dengan tanggal pertamanya. Di bulan yang lebih pendek jatuh pada hari terakhirnya.</param>
public sealed record Repeat(RepeatUnit Unit, int Every = 1, int Days = 0, int Date = 0)
{
    public const int Workdays = 0b0111110, AllDays = 0b1111111;

    public static int Bit(DayOfWeek day) => 1 << (int)day;

    /// <summary>Menetapkan hari atau tanggalnya dari kejadian pertama, supaya tidak bergeser sesudahnya.</summary>
    public Repeat From(DateTime first) => Unit switch
    {
        RepeatUnit.Week when Days == 0 => this with { Days = Bit(first.DayOfWeek) },
        RepeatUnit.Month when Date == 0 => this with { Date = first.Day },
        _ => this,
    };

    /// <summary>Kejadian berikutnya setelah <paramref name="after"/>, pada jam yang sama dengan <paramref name="anchor"/>.</summary>
    /// <param name="anchor">Kejadian yang sudah diketahui; pengulangan dua pekan sekali dihitung dari sini.</param>
    public DateTime Next(DateTime anchor, DateTime after)
    {
        var rule = From(anchor);
        var day = after.Date > anchor.Date ? after.Date : anchor.Date;
        for (int i = 0, most = Math.Clamp(Every, 1, 120) * 31 + 62; i <= most; i++, day = day.AddDays(1))
            if (day + anchor.TimeOfDay is var at && at > after && rule.Falls(anchor.Date, day)) return at;
        return anchor;
    }

    private bool Falls(DateTime anchor, DateTime day)
    {
        int every = Math.Clamp(Every, 1, 120);
        return Unit switch
        {
            RepeatUnit.Day => (day - anchor).Days % every == 0,
            RepeatUnit.Week => (Days & Bit(day.DayOfWeek)) != 0 && (Monday(day) - Monday(anchor)).Days / 7 % every == 0,
            _ => day.Day == Math.Min(Date, DateTime.DaysInMonth(day.Year, day.Month)) && ((day.Year - anchor.Year) * 12 + day.Month - anchor.Month) % every == 0,
        };

        static DateTime Monday(DateTime d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    }

    /// <summary>"Setiap Senin, Kamis", "Setiap bulan, tanggal 5".</summary>
    public string Text => Unit switch
    {
        RepeatUnit.Day => Every == 1 ? T("Setiap hari") : T("Setiap {0} hari", Every),
        RepeatUnit.Week when Every > 1 => T("Setiap {0} minggu", Every) + (Days == 0 ? "" : ", " + Names),
        RepeatUnit.Week => Days switch { 0 => T("Setiap {0} minggu", 1), AllDays => T("Setiap hari"), Workdays => T("Setiap hari kerja"), _ => T("Setiap {0}", Names) },
        _ => Every == 12 ? T("Setiap tahun") : Date == 0 ? T("Setiap bulan") : T("Setiap bulan, tanggal {0}", Date),
    };

    private string Names => string.Join(", ", Enumerable.Range(1, 7).Select(i => (DayOfWeek)(i % 7)).Where(d => (Days & Bit(d)) != 0).Select(d => Culture.DateTimeFormat.GetDayName(d)));

    /// <summary>Bentuk yang disimpan di basis data.</summary>
    public string Code => $"{Unit}|{Every}|{Days}|{Date}";

    /// <returns>Null bila kosong atau bukan aturan yang dikenal, misalnya dari versi yang lebih baru.</returns>
    public static Repeat? Parse(string? code) =>
        code?.Split('|') is [var unit, var every, var days, var date] && Enum.TryParse<RepeatUnit>(unit, out var u) && Enum.IsDefined(u)
        && int.TryParse(every, out int e) && int.TryParse(days, out int d) && int.TryParse(date, out int t) && e is >= 1 and <= 120 && d is >= 0 and <= AllDays && t is >= 0 and <= 31
            ? new(u, e, d, t) : null;
}
