using System.Globalization;

namespace Lekuk.Core.Daily;

public enum PrayerMethod { Kemenag, Jakim, Muis, MuslimWorldLeague, Egypt, Karachi, UmmAlQura, NorthAmerica, Turkey }
public enum Prayer { Imsak, Fajr, Sunrise, Dhuhr, Asr, Maghrib, Isha }

/// <summary>Satu waktu dalam jadwal ibadah, baik hasil hitungan maupun jadwal kustom.</summary>
/// <param name="Alerts">Imsak dan terbit hanya informasi.</param>
public sealed record WorshipTime(string Key, string Name, DateTimeOffset At, bool Alerts = true);

public sealed record CustomTime(string Name, TimeOnly At);

/// <summary>
/// Waktu salat dihitung di komputer ini dari posisi matahari, tanpa internet.
/// Metode Kemenag dicocokkan dengan jadwal resmi lima kota; selisihnya paling banyak satu menit,
/// kecuali waktu terbit di dataran tinggi yang bisa dua menit.
/// </summary>
public static class PrayerTimes
{
    private sealed record Rule(double Fajr, double Isha, int IshaMinutes = 0, bool Kemenag = false);

    private static Rule RuleOf(PrayerMethod method) => method switch
    {
        PrayerMethod.Kemenag => new(20, 18, Kemenag: true),
        PrayerMethod.Jakim or PrayerMethod.Muis => new(method == PrayerMethod.Jakim ? 18 : 20, 18),
        PrayerMethod.MuslimWorldLeague => new(18, 17),
        PrayerMethod.Egypt => new(19.5, 17.5),
        PrayerMethod.Karachi => new(18, 18),
        PrayerMethod.UmmAlQura => new(18.5, 0, 90),
        PrayerMethod.NorthAmerica => new(15, 15),
        _ => new(18, 17),
    };

    /// <param name="corrections">Koreksi menit menurut urutan <see cref="Prayer"/>; boleh kosong.</param>
    public static IReadOnlyList<WorshipTime> Day(DateOnly date, Place place, PrayerMethod method, bool hanafi = false, int[]? corrections = null)
    {
        var rule = RuleOf(method);
        double lat = Math.Clamp(place.Latitude, -89.5, 89.5), lon = place.Longitude;
        double day = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).Subtract(new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays - lon / 360;
        double horizon = 0.833 + 0.0347 * Math.Sqrt(Math.Clamp(place.Elevation, 0, 5000));

        double fajr = 5, rise = 6, noon = 12, asr = 15, set = 18, isha = 19;
        for (int i = 0; i < 3; i++)
        {
            fajr = At(rule.Fajr, fajr, true);
            rise = At(horizon, rise, true);
            noon = Noon(noon);
            asr = Shadow(hanafi ? 2 : 1, asr);
            set = At(horizon, set, false);
            isha = At(rule.Isha, isha, false);
        }
        // Lintang tinggi: matahari bisa tidak pernah cukup rendah, jadi dipakai bagian malam sesuai sudutnya.
        double night = 24 - (set - rise);
        if (double.IsNaN(fajr) || rise - fajr > rule.Fajr / 60 * night) fajr = rise - rule.Fajr / 60 * night;
        if (rule.IshaMinutes > 0) isha = set + rule.IshaMinutes / 60.0;
        else if (double.IsNaN(isha) || isha - set > rule.Isha / 60 * night) isha = set + rule.Isha / 60 * night;
        if (double.IsNaN(rise + set)) return []; // siang atau malam terus-menerus

        double[] hours = [fajr, fajr, rise, noon, asr, set, isha];
        var zone = place.Zone();
        var result = new List<WorshipTime>();
        foreach (var prayer in Enum.GetValues<Prayer>())
        {
            double utcMinutes = (hours[(int)prayer] - lon / 15) * 60;
            double minutes = !rule.Kemenag ? Math.Round(utcMinutes) : prayer switch
            {
                Prayer.Sunrise => Math.Floor(utcMinutes) - 2,
                Prayer.Dhuhr => Math.Ceiling(utcMinutes) + 3,
                _ => Math.Ceiling(utcMinutes) + 2,
            };
            if (prayer == Prayer.Imsak) minutes -= 10;
            if (corrections is not null && corrections.Length > (int)prayer) minutes += corrections[(int)prayer];
            var utc = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMinutes(minutes);
            result.Add(new(prayer.ToString(), Name(prayer), TimeZoneInfo.ConvertTime(utc, zone), prayer is not (Prayer.Imsak or Prayer.Sunrise)));
        }
        return result;

        double Noon(double t) => 12 - Sun(day + t / 24).Equation;
        double At(double angle, double t, bool morning)
        {
            var (declination, equation) = Sun(day + t / 24);
            double hour = Math.Acos((-Sin(angle) - Sin(declination) * Sin(lat)) / (Cos(declination) * Cos(lat))) * 180 / Math.PI / 15;
            return 12 - equation + (morning ? -hour : hour);
        }
        double Shadow(int factor, double t)
        {
            double altitude = Math.Atan(1 / (factor + Math.Tan(Math.Abs(lat - Sun(day + t / 24).Declination) * Math.PI / 180))) * 180 / Math.PI;
            return At(-altitude, t, false);
        }
    }

    public static IReadOnlyList<WorshipTime> Custom(DateOnly date, IEnumerable<CustomTime> times) =>
        [.. times.OrderBy(t => t.At).Select(t => new WorshipTime(t.Name, t.Name, new DateTimeOffset(date.ToDateTime(t.At))))];

    /// <summary>Waktu yang tepat baru saja tiba, dan yang pengingat awalnya baru saja tiba.</summary>
    /// <param name="local">Jam sekarang di kota jadwalnya.</param>
    /// <param name="early">Berapa menit sebelumnya diingatkan; 0 berarti tidak.</param>
    public static IEnumerable<(WorshipTime Time, bool Early)> Due(Func<DateOnly, IReadOnlyList<WorshipTime>> day, DateTime local, DateTimeOffset from, DateTimeOffset now, int early)
    {
        var today = DateOnly.FromDateTime(local);
        IEnumerable<WorshipTime> times = day(today);
        // Pengingat untuk waktu sesaat setelah tengah malam sudah berbunyi sehari sebelumnya.
        if (early > 0 && DateOnly.FromDateTime(local.AddMinutes(early)) != today) times = times.Concat(day(today.AddDays(1)));
        foreach (var time in times.Where(t => t.Alerts))
        {
            if (early > 0 && Crossed(time.At.AddMinutes(-early))) yield return (time, true);
            if (Crossed(time.At)) yield return (time, false);
        }

        bool Crossed(DateTimeOffset at) => at > from && at <= now;
    }

    public static string Name(Prayer prayer) => prayer switch
    {
        Prayer.Imsak => T("Imsak"),
        Prayer.Fajr => T("Subuh"),
        Prayer.Sunrise => T("Terbit"),
        Prayer.Dhuhr => T("Zuhur"),
        Prayer.Asr => T("Asar"),
        Prayer.Maghrib => T("Magrib"),
        _ => T("Isya"),
    };

    /// <summary>Tanggal Hijriah menurut kalender Umm al-Qura; penetapan di Indonesia bisa berbeda satu hari.</summary>
    public static string Hijri(DateTime date, int correction)
    {
        var calendar = new UmAlQuraCalendar();
        date = date.AddDays(correction);
        if (date < calendar.MinSupportedDateTime || date > calendar.MaxSupportedDateTime) return "";
        string[] months = ["Muharam", "Safar", "Rabiulawal", "Rabiulakhir", "Jumadilawal", "Jumadilakhir", "Rajab", "Syakban", "Ramadan", "Syawal", "Zulkaidah", "Zulhijah"];
        return $"{calendar.GetDayOfMonth(date)} {T(months[calendar.GetMonth(date) - 1])} {calendar.GetYear(date)} H";
    }

    // Posisi matahari ringkas dari Astronomical Almanac; ketelitiannya jauh di bawah satu menit.
    private static (double Declination, double Equation) Sun(double days)
    {
        double g = 357.529 + 0.98560028 * days, q = 280.459 + 0.98564736 * days;
        double l = q + 1.915 * Sin(g) + 0.020 * Sin(2 * g), e = 23.439 - 0.00000036 * days;
        double ascension = Math.Atan2(Cos(e) * Sin(l), Cos(l)) * 180 / Math.PI / 15;
        double equation = (q / 15 - ascension) % 24;
        return (Math.Asin(Sin(e) * Sin(l)) * 180 / Math.PI, equation > 12 ? equation - 24 : equation < -12 ? equation + 24 : equation);
    }

    private static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);
    private static double Cos(double degrees) => Math.Cos(degrees * Math.PI / 180);
}
