using System.Globalization;
using System.Net;
using Lekuk.Core.Daily;

namespace Lekuk.Tests;

public sealed class DailyTests : IDisposable
{
    // Kamis, 24 Desember 2026 pukul 14.05
    private static readonly DateTime Now = new(2026, 12, 24, 14, 5, 0);
    private static readonly TimeSpan Morning = TimeSpan.FromHours(8);
    private readonly string _folder = Directory.CreateTempSubdirectory("lekuk-harian-").FullName;
    private readonly Store _store = new(":memory:");

    public void Dispose()
    {
        _store.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void Jarak_antar_tempat_dihitung_di_permukaan_bumi()
    {
        var jakarta = new Place("Jakarta", -6.2088, 106.8456);
        Assert.InRange(jakarta.KilometersTo(-6.9175, 107.6191), 112, 120); // Bandung
        Assert.Equal(0, jakarta.KilometersTo(jakarta.Latitude, jakarta.Longitude));
        Assert.InRange(new Place("Fiji", -17, 179.9).KilometersTo(-17, -179.9), 15, 30); // melewati garis tanggal
    }

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "Data", name);

    [Theory]
    [InlineData("Beli susu", "Beli susu", null, null)]
    [InlineData("rapat besok jam 10", "Rapat", null, "25/12 10:00")]
    [InlineData("rapat besok jam 10 sampai 11", "Rapat", "25/12 10:00", "25/12 11:00")]
    [InlineData("rapat tim 10.00-11.30 besok", "Rapat tim", "25/12 10:00", "25/12 11:30")]
    [InlineData("kirim laporan jumat 17:00", "Kirim laporan", null, "25/12 17:00")]
    [InlineData("kirim laporan hari jumat jam 5 sore", "Kirim laporan", null, "25/12 17:00")]
    [InlineData("servis motor kamis", "Servis motor", null, "31/12")]
    [InlineData("bayar pajak tgl 5", "Bayar pajak", null, "05/01")]
    [InlineData("bayar pajak 28 des", "Bayar pajak", null, "28/12")]
    [InlineData("ulang tahun ibu 3 maret", "Ulang tahun ibu", null, "03/03")]
    [InlineData("kontrol gigi 02/01/2027 09.30", "Kontrol gigi", null, "02/01 09:30")]
    [InlineData("telepon bank jam 3", "Telepon bank", null, "24/12 15:00")]
    [InlineData("telepon bank jam 9", "Telepon bank", null, "24/12 21:00")]
    [InlineData("telepon bank 09.30", "Telepon bank", null, "25/12 09:30")]
    [InlineData("nonton jam 7 malam", "Nonton", null, "24/12 19:00")]
    [InlineData("nonton malam ini", "Nonton", null, "24/12 19:00")]
    [InlineData("lari besok pagi", "Lari", null, "25/12 08:00")]
    [InlineData("angkat jemuran 10 menit lagi", "Angkat jemuran", null, "24/12 14:15")]
    [InlineData("perpanjang domain 2 minggu lagi", "Perpanjang domain", null, "07/01")]
    [InlineData("mulai kerja besok jam 8", "Kerja", "25/12 08:00", null)]
    [InlineData("kumpulkan tugas sebelum besok jam 12", "Kumpulkan tugas", null, "25/12 12:00")]
    [InlineData("call mom tomorrow at 9am", "Call mom", null, "25/12 09:00")]
    [InlineData("beli 2 buku", "Beli 2 buku", null, null)]
    [InlineData("baca bab 3 besok", "Baca bab 3", null, "25/12")]
    [InlineData("rilis versi 2.10", "Rilis versi 2.10", null, null)]
    [InlineData("transfer 50.000 besok", "Transfer 50.000", null, "25/12")]
    [InlineData("besok", "Besok", null, null)]
    [InlineData("tugas 31 februari", "Tugas 31 februari", null, null)]
    public void Reads_task_schedule(string text, string title, string? start, string? due)
    {
        var task = QuickText.Task(text, Now);
        Assert.Equal(title, task.Title);
        Assert.Equal(start, Show(task.Start, false));
        Assert.Equal(due, Show(task.Due, task.AllDay));
        static string? Show(DateTime? t, bool day) => t?.ToString(day ? "dd/MM" : "dd/MM HH:mm", CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("minum obat setiap 2 jam", "Minum obat", 120, null)]
    [InlineData("tiap 30 menit berdiri", "Berdiri", 30, null)]
    [InlineData("jurnal setiap hari 21.00", "Jurnal", 0, "21:00")]
    [InlineData("stretch every hour", "Stretch", 60, null)]
    public void Reads_recurring_reminder(string text, string title, int minutes, string? at) =>
        Assert.Equal(new QuickReminder(title, minutes, at is null ? null : TimeOnly.Parse(at)), QuickText.Reminder(text));

    [Fact]
    public void Text_without_interval_is_not_a_recurring_reminder() => Assert.Null(QuickText.Reminder("minum obat"));

    [Theory]
    [InlineData("kopi 25rb", -25000, "Makan", "Kopi")]
    [InlineData("makan siang 32.000 #kantor", -32000, "Kantor", "Makan siang")]
    [InlineData("+5jt gaji desember", 5000000, "Gaji", "Gaji desember")]
    [InlineData("gaji 7,5 juta", 7500000, "Gaji", "Gaji")]
    [InlineData("2 bakso rp 40.000", -40000, "Makan", "2 bakso")]
    [InlineData("bensin 1.250.000", -1250000, "Transportasi", "Bensin")]
    [InlineData("lunch $12.50", -12.5, "Makan", "Lunch")]
    [InlineData("hadiah 100k", -100000, "Lainnya", "Hadiah")]
    public void Reads_money(string text, double amount, string category, string note) =>
        Assert.Equal(new QuickMoney((decimal)amount, category, note), QuickText.Money(text));

    [Fact]
    public void Money_needs_an_amount() => Assert.Null(QuickText.Money("makan siang"));

    [Fact]
    public void Tasks_alert_once_and_can_be_snoozed()
    {
        var book = new TaskBook(_store);
        long id = book.Add(QuickText.Task("rapat 15.00-16.00", Now), Now);
        Assert.Empty(book.TakeAlerts(Now.AddMinutes(54), Morning));
        Assert.Equal(id, Assert.Single(book.TakeAlerts(Now.AddMinutes(55), Morning)).Id);
        Assert.Empty(book.TakeAlerts(Now.AddMinutes(56), Morning));
        book.Snooze(id, Now.AddMinutes(61));
        Assert.Empty(book.TakeAlerts(Now.AddMinutes(60), Morning));
        Assert.Single(book.TakeAlerts(Now.AddMinutes(61), Morning));
        Assert.Single(book.TakeAlerts(Now.AddMinutes(116), Morning)); // tenggat
        book.SetDone(id, true, Now);
        Assert.Empty(book.TakeAlerts(Now.AddDays(1), Morning));
        Assert.Equal(id, Assert.Single(book.RecentDone(5)).Id);
    }

    [Fact]
    public void All_day_task_alerts_in_the_morning_and_past_schedule_never_alerts()
    {
        var book = new TaskBook(_store);
        book.Add(QuickText.Task("bayar pajak besok", Now), Now);
        book.Add(new("Sudah lewat", null, Now.AddHours(-3)), Now);
        Assert.Empty(book.TakeAlerts(Now.AddHours(17.9), Morning));
        Assert.Equal("Bayar pajak", Assert.Single(book.TakeAlerts(Now.AddHours(18), Morning)).Title);
    }

    [Fact]
    public void Tasks_are_sorted_grouped_and_restorable()
    {
        var book = new TaskBook(_store);
        foreach (string text in new[] { "tanpa jadwal", "minggu depan rapat", "besok kirim", "hari ini cek" }) book.Add(QuickText.Task(text, Now), Now);
        book.Add(new("Terlambat", null, Now.AddHours(-2)), Now);
        Assert.Equal([TaskGroup.Overdue, TaskGroup.Today, TaskGroup.Tomorrow, TaskGroup.Later, TaskGroup.Someday], book.Open.OrderBy(t => t.Group(Now)).Select(t => t.Group(Now)));
        var first = book.Open[0];
        book.Delete(first.Id);
        Assert.Equal(4, book.Open.Count);
        book.Restore(first);
        Assert.Contains(first, book.Open);
        Assert.Equal(2, book.Between(Now.Date, Now.Date.AddDays(1)).Count);
    }

    [Fact]
    public void Progress_follows_every_task_as_it_changes()
    {
        var (book, now) = (new TaskBook(_store), DateTime.Now);
        Assert.Equal(0, book.Progress);
        long first = book.Add(new("Pertama"), now);
        Assert.Equal(0, book.Progress);
        book.SetDone(first, true, now);
        Assert.Equal(1, book.Progress);
        long second = book.Add(new("Tanpa jadwal"), now);
        Assert.Equal(1 / 2.0, book.Progress);
        long third = book.Add(new("Besok", null, now.AddDays(1)), now);
        Assert.Equal(1 / 3.0, book.Progress);
        book.SetDone(second, true, now);
        Assert.Equal(2 / 3.0, book.Progress);
        book.Delete(third);
        Assert.Equal(1, book.Progress);
        book.SetDone(first, false, now);
        Assert.Equal(1 / 2.0, book.Progress);
    }

    [Theory]
    [InlineData("rapat besok jam 10 sampai 11")]
    [InlineData("bayar pajak 28 des")]
    [InlineData("mulai kerja besok jam 8")]
    [InlineData("nonton jam 7 malam")]
    [InlineData("tanpa jadwal")]
    public void Editing_text_reads_back_the_same_schedule(string text)
    {
        var book = new TaskBook(_store);
        book.Add(QuickText.Task(text, Now), Now);
        var item = book.Open[0];
        Assert.Equal(new QuickTask(item.Title, item.Start, item.Due, item.AllDay), QuickText.Task(TaskText.Editable(item), Now));
    }

    [Fact]
    public void Water_reminder_respects_hours_goal_and_snooze()
    {
        var plan = new WaterPlan(2000, true, 60, 8, 21);
        Assert.Equal(Now.AddMinutes(60), plan.Next(Now, Now, null, 500));
        Assert.Equal(Now.Date.AddHours(9), plan.Next(Now.Date.AddHours(6), null, null, 0));
        Assert.Equal(Now.AddMinutes(10), plan.Next(Now, Now, Now.AddMinutes(10), 500));
        var tomorrow = Now.Date.AddDays(1).AddHours(9);
        Assert.Equal(tomorrow, plan.Next(Now, Now, null, 2000));
        Assert.Equal(tomorrow, plan.Next(Now.Date.AddHours(20.5), Now.Date.AddHours(20.5), null, 0));
        Assert.Null((plan with { Remind = false }).Next(Now, null, null, 0));
    }

    [Fact]
    public void Water_is_counted_per_day_and_undone()
    {
        var book = new WaterBook(_store);
        book.Add(250, Now.AddDays(-1));
        book.Add(250, Now);
        book.Add(500, Now.AddMinutes(1));
        Assert.Equal([0, 250, 750], book.Days(3, Now).Select(d => d.Ml));
        Assert.True(book.Undo(Now));
        Assert.True(book.Undo(Now));
        Assert.False(book.Undo(Now)); // catatan kemarin tidak ikut terhapus
        Assert.Equal([250, 0], book.Days(2, Now).Select(d => d.Ml));
    }

    [Fact]
    public void Recurring_reminders_fire_once_after_long_sleep()
    {
        var book = new ReminderBook();
        book.Add(new("Berdiri", 30, null), Now);
        book.Add(new("Jurnal", 0, new TimeOnly(21, 0)), Now);
        book.Add(new("Mati", 1, null), Now);
        book.Change(3, r => r with { Enabled = false });
        Assert.Empty(book.Take(Now.AddMinutes(29)));
        Assert.Equal(["Berdiri", "Jurnal"], book.Take(Now.AddHours(40)).Select(r => r.Text));
        Assert.Empty(book.Take(Now.AddHours(40)));
        Assert.Equal(Now.Date.AddDays(2).AddHours(21), book.Items[1].Next());
    }

    [Fact]
    public void Money_month_groups_spending_and_exports_safe_csv()
    {
        var book = new MoneyBook(_store);
        book.Add(new(5_000_000, "Gaji", ""), Now);
        book.Add(new(-25_000, "Makan", "Kopi"), Now);
        book.Add(new(-12.5m, "Makan", "=1+1"), Now.AddMinutes(1));
        book.Add(new(-99_000, "Belanja", "Bulan lalu"), Now.AddMonths(-1));
        var month = book.Month(Now);
        Assert.Equal((5_000_000m, 25_012.5m), (month.In, month.Out));
        Assert.Equal(("Makan", 25_012.5m), Assert.Single(month.Spending));
        Assert.Contains("\"'=1+1\",-12.5", book.Csv());
        book.Delete(month.Entries[0].Id);
        Assert.Equal(25_000m, book.Month(Now).Out);
        Assert.Equal(("-Rp 25.000", "1,2 jt", "350 rb"), (MoneyBook.Format(-25000, "Rp"), MoneyBook.Short(1_234_000), MoneyBook.Short(350_000)));
    }

    [Fact]
    public void Data_survives_reopen_and_corrupt_file_is_set_aside()
    {
        string path = Path.Combine(_folder, "data.db");
        using (var store = new Store(path)) new TaskBook(store).Add(new("Tetap ada"), Now);
        using (var store = new Store(path)) Assert.Equal("Tetap ada", Assert.Single(new TaskBook(store).Open).Title);
        File.WriteAllText(path, new string('x', 5000));
        using (var store = new Store(path)) Assert.Empty(new TaskBook(store).Open);
        Assert.True(File.Exists(path + ".rusak"));
    }

    [Fact]
    public void Prayer_times_match_official_schedule_within_a_minute()
    {
        var rows = File.ReadAllLines(Data("jadwal-kemenag.csv")).Skip(1).Select(l => l.Split(',')).ToList();
        Assert.Equal(20, rows.Count);
        int same = 0, all = 0;
        foreach (var r in rows)
        {
            var place = new Place(r[0], double.Parse(r[1], CultureInfo.InvariantCulture), double.Parse(r[2], CultureInfo.InvariantCulture), r[3], double.Parse(r[4]));
            var day = PrayerTimes.Day(DateOnly.Parse(r[5], CultureInfo.InvariantCulture), place, PrayerMethod.Kemenag).ToDictionary(t => t.Key);
            string[] names = ["Fajr", "Sunrise", "Dhuhr", "Asr", "Maghrib", "Isha"];
            for (int i = 0; i < names.Length; i++)
            {
                double difference = (TimeOnly.FromDateTime(day[names[i]].At.DateTime).ToTimeSpan() - TimeSpan.Parse(r[6 + i])).TotalMinutes;
                Assert.True(Math.Abs(difference) <= (names[i] == "Sunrise" && place.Elevation > 500 ? 2 : 1), $"{r[0]} {r[5]} {names[i]}: selisih {difference} menit");
                all++;
                if (difference == 0) same++;
            }
        }
        Assert.True(same >= all * 0.8, $"{same}/{all} persis sama");
    }

    [Fact]
    public void Prayer_times_apply_corrections_zone_and_extreme_latitudes()
    {
        var jayapura = new Place("Jayapura", -2.53, 140.72, "Asia/Jayapura");
        var date = new DateOnly(2026, 12, 24);
        var plain = PrayerTimes.Day(date, jayapura, PrayerMethod.Kemenag);
        var moved = PrayerTimes.Day(date, jayapura, PrayerMethod.Kemenag, corrections: [0, 2, 0, 0, 0, -3, 0]);
        Assert.Equal(TimeSpan.FromHours(9), plain[1].At.Offset);
        Assert.Equal((2, -3), ((moved[1].At - plain[1].At).TotalMinutes, (moved[5].At - plain[5].At).TotalMinutes));
        var oslo = PrayerTimes.Day(new(2026, 6, 21), new("Oslo", 59.91, 10.75, "Europe/Oslo"), PrayerMethod.MuslimWorldLeague);
        Assert.Equal(oslo.OrderBy(t => t.At), oslo);
        Assert.Empty(PrayerTimes.Day(new(2026, 6, 21), new("Tromso", 69.65, 18.96, "Europe/Oslo"), PrayerMethod.MuslimWorldLeague));
        Assert.StartsWith("15 Rajab 1448", PrayerTimes.Hijri(new(2026, 12, 24), 0));
    }

    [Fact]
    public void Weather_reads_real_response_and_skips_past_hours()
    {
        var now = new DateTimeOffset(2026, 12, 23, 23, 50, 0, TimeSpan.FromHours(7));
        var report = OpenMeteo.Read(File.ReadAllText(Data("cuaca.json")), "Jakarta", now);
        Assert.Equal((25.7, Sky.PartlyCloudy, false), (report.Temperature, report.Sky, report.IsDay));
        Assert.Equal(new DateTime(2026, 12, 23, 23, 0, 0), report.Upcoming(now).First().Time);
        Assert.Equal(7, report.Days.Length);
        Assert.Equal(("26°", "78°"), (OpenMeteo.Degrees(25.7, false), OpenMeteo.Degrees(25.7, true)));
    }

    [Fact]
    public async Task City_search_sends_only_the_typed_name()
    {
        var http = new FakeHttp(_ => """{"results":[{"name":"Bandung","latitude":-6.9,"longitude":107.6,"timezone":"Asia/Jakarta","country":"Indonesia","admin1":"Jawa Barat"}]}""", HttpStatusCode.OK);
        var found = await new OpenMeteo(new HttpClient(http)).FindAsync(" bandung ", "id");
        Assert.Equal(new Place("Bandung", -6.9, 107.6, "Asia/Jakarta", 0, "Jawa Barat, Indonesia"), Assert.Single(found));
        Assert.Empty(await new OpenMeteo(new HttpClient(http)).FindAsync("b", "id"));
        Assert.Equal(1, http.Calls);
    }
}
