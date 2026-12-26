using System.Globalization;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Microsoft.Data.Sqlite;

namespace Lekuk.Tests;

[Collection("Bahasa")]
public sealed class RepeatTests : IDisposable
{
    // Kamis, 24 Desember 2026 pukul 14.05
    private static readonly DateTime Now = new(2026, 12, 24, 14, 5, 0);
    private readonly Store _store = new(":memory:");

    public RepeatTests() => Use("id");

    public void Dispose()
    {
        _store.Dispose();
        Use("id");
    }

    private static void Use(string code) => L.Use(L.All.First(l => l.Code == code).Id, CultureInfo.GetCultureInfo("en-US"));
    private static string? Show(DateTime? t, bool day) => t?.ToString(day ? "dd/MM" : "dd/MM HH:mm", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("id", "buang sampah setiap senin dan kamis", "Buang sampah", "24/12", "Setiap Senin, Kamis")]
    [InlineData("id", "senam setiap jumat jam 6", "Senam", "25/12 06:00", "Setiap Jumat")]
    [InlineData("id", "rapat setiap kamis jam 9", "Rapat", "31/12 09:00", "Setiap Kamis")] // jam 9 hari ini sudah lewat
    [InlineData("id", "rapat setiap kamis jam 4 sore", "Rapat", "24/12 16:00", "Setiap Kamis")]
    [InlineData("id", "lari setiap hari minggu pagi", "Lari", "27/12 08:00", "Setiap Minggu")]
    [InlineData("id", "cek stok setiap minggu", "Cek stok", "24/12", "Setiap Kamis")]
    [InlineData("id", "ganti seprai setiap 2 minggu", "Ganti seprai", "24/12", "Setiap 2 minggu, Kamis")]
    [InlineData("id", "ganti seprai setiap 2 minggu mulai sabtu", "Ganti seprai", "26/12", "Setiap 2 minggu, Sabtu")]
    [InlineData("id", "siram tanaman setiap 3 hari", "Siram tanaman", "24/12", "Setiap 3 hari")]
    [InlineData("id", "minum vitamin setiap hari jam 8", "Minum vitamin", "25/12 08:00", "Setiap hari")]
    [InlineData("id", "absen setiap hari kerja jam 8", "Absen", "25/12 08:00", "Setiap hari kerja")]
    [InlineData("id", "bayar listrik setiap tanggal 5", "Bayar listrik", "05/01", "Setiap bulan, tanggal 5")]
    [InlineData("id", "bayar kos setiap bulan tanggal 31 jam 10", "Bayar kos", "31/12 10:00", "Setiap bulan, tanggal 31")]
    [InlineData("id", "ulang tahun ibu 3 maret setiap tahun", "Ulang tahun ibu", "03/03", "Setiap tahun")]
    [InlineData("id", "minum obat setiap 2 jam", "Minum obat setiap 2 jam", null, null)] // terlalu sering untuk tugas
    [InlineData("id", "setiap hari jumat", "Setiap hari jumat", null, null)]
    [InlineData("en", "take out trash every monday and thursday", "Take out trash", "24/12", "Every Monday, Thursday")]
    [InlineData("en", "yoga on mondays at 7am", "Yoga", "28/12 07:00", "Every Monday")]
    [InlineData("en", "standup every weekday at 9am", "Standup", "25/12 09:00", "Every weekday")]
    [InlineData("en", "pay rent every month on the 1st", "Pay rent", "01/01", "Every month on day 1")]
    [InlineData("es", "yoga los lunes a las 7:00", "Yoga", "28/12 07:00", "Cada semana: lunes")]
    [InlineData("es", "sacar la basura todos los lunes y jueves", "Sacar la basura", "24/12", "Cada semana: lunes, jueves")]
    [InlineData("ms", "senaman setiap Jumaat pukul 7 pagi", "Senaman", "25/12 07:00", "Setiap Jumaat")]
    [InlineData("ru", "йога по понедельникам в 19:00", "Йога", "28/12 19:00", "Каждую неделю: понедельник")]
    [InlineData("ru", "отчёт каждую пятницу", "Отчёт", "25/12", "Каждую неделю: пятница")]
    public void Tugas_berulang_terbaca(string language, string text, string title, string? due, string? repeat)
    {
        Use(language);
        var task = QuickText.Task(text, Now);
        Assert.Equal((title, due, repeat), (task.Title, Show(task.Due, task.AllDay), task.Repeat?.Text));
    }

    // Contoh yang ditulis di halaman kosong harus benar-benar terbaca.
    [Theory]
    [InlineData("id", "setiap senin jam 8", "setiap 30 menit", "setiap hari 21.00")]
    [InlineData("en", "every Monday at 8 AM", "every 30 minutes", "every day at 9 PM")]
    [InlineData("es", "cada lunes a las 8:00", "cada 30 minutos", "todos los días a las 21:00")]
    [InlineData("ms", "setiap Isnin pukul 8 pagi", "setiap 30 minit", "setiap hari pukul 9 malam")]
    [InlineData("ru", "каждый понедельник в 8:00", "каждые 30 минут", "каждый день в 21:00")]
    public void Contoh_di_halaman_terbaca(string language, string weekly, string often, string daily)
    {
        Use(language);
        var task = QuickText.Task("Abc " + weekly, Now);
        Assert.Equal(("Abc", new DateTime(2026, 12, 28, 8, 0, 0), new Repeat(RepeatUnit.Week, 1, Repeat.Bit(DayOfWeek.Monday))), (task.Title, task.Due, task.Repeat));
        Assert.Equal(new QuickReminder("Abc", 0, new TimeOnly(8, 0), task.Repeat), QuickText.Reminder("Abc " + weekly));
        Assert.Equal(new QuickReminder("Abc", 30, null), QuickText.Reminder("Abc " + often));
        Assert.Equal(new QuickReminder("Abc", 0, new TimeOnly(21, 0)), QuickText.Reminder("Abc " + daily));
    }

    [Theory]
    [InlineData("senam setiap jumat jam 6", "Senam", "06:00", "25/12 06:00")]
    [InlineData("setiap senin dan rabu buang sampah", "Buang sampah", "08:00", "28/12 08:00")]
    [InlineData("bayar listrik setiap tanggal 5 jam 10", "Bayar listrik", "10:00", "05/01 10:00")]
    [InlineData("absen setiap hari kerja 07.30", "Absen", "07:30", "25/12 07:30")]
    public void Pengingat_mingguan_dan_bulanan(string text, string title, string at, string next)
    {
        var read = QuickText.Reminder(text)!;
        Assert.Equal((title, 0, at), (read.Text, read.EveryMinutes, read.At?.ToString("HH:mm", CultureInfo.InvariantCulture)));
        var book = new ReminderBook();
        book.Add(read, Now);
        Assert.Equal(next, Show(book.Items[0].Next(), false));
        // Berbunyi sekali, lalu pindah ke kejadian berikutnya.
        var first = book.Items[0].Next();
        Assert.Empty(book.Take(first.AddMinutes(-1)));
        Assert.Single(book.Take(first));
        Assert.Empty(book.Take(first.AddMinutes(1)));
        Assert.True(book.Items[0].Next() > first);
    }

    [Fact]
    public void Pengingat_tersimpan_dan_terbaca_lagi()
    {
        string folder = Directory.CreateTempSubdirectory("lekuk-ulang-").FullName;
        try
        {
            var file = new JsonFile<ReminderBook>(Path.Combine(folder, "pengingat.json"));
            var book = new ReminderBook();
            book.Add(QuickText.Reminder("senam setiap jumat jam 6")!, Now);
            book.Add(QuickText.Reminder("minum obat setiap 2 jam")!, Now);
            Assert.True(file.TrySave(book));
            Assert.Equal(book.Items, file.Load().Items);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Tanggal_31_jatuh_di_hari_terakhir_bulan_pendek_dan_kembali_lagi()
    {
        var rule = new Repeat(RepeatUnit.Month, 1, 0, 31);
        var at = new DateTime(2026, 12, 31, 9, 0, 0);
        var seen = new List<string>();
        for (int i = 0; i < 4; i++) seen.Add(Show(at = rule.Next(at, at), true)!);
        Assert.Equal(["31/01", "28/02", "31/03", "30/04"], seen);
    }

    [Fact]
    public void Setahun_sekali_dan_dua_pekan_sekali()
    {
        var birthday = new DateTime(2027, 3, 3);
        Assert.Equal(new DateTime(2028, 3, 3), new Repeat(RepeatUnit.Month, 12, 0, 3).Next(birthday, birthday));
        var friday = new DateTime(2026, 12, 25);
        Assert.Equal(friday.AddDays(14), new Repeat(RepeatUnit.Week, 2, Repeat.Bit(DayOfWeek.Friday)).Next(friday, friday));
        Assert.Equal(friday.AddDays(28), new Repeat(RepeatUnit.Week, 2, Repeat.Bit(DayOfWeek.Friday)).Next(friday, friday.AddDays(15)));
    }

    [Fact]
    public void Aturan_yang_tidak_dikenal_diabaikan()
    {
        var rule = new Repeat(RepeatUnit.Week, 2, 18);
        Assert.Equal(rule, Repeat.Parse(rule.Code));
        Assert.All([null, "", "Week", "Week|0|1|0", "Week|1|999|0", "Year|1|0|0", "9|1|0|0", "Month|1|0|40"], bad => Assert.Null(Repeat.Parse(bad)));
    }

    [Fact]
    public void Tugas_yang_selesai_dijadwalkan_lagi_sekali()
    {
        var book = new TaskBook(_store);
        long id = book.Add(QuickText.Task("rapat setiap jumat 10.00-11.00", Now), Now);
        var friday = Now.Date.AddDays(1);
        book.SetDone(id, true, friday.AddHours(11.5));
        var next = Assert.Single(book.Open);
        Assert.Equal((friday.AddDays(7).AddHours(10), friday.AddDays(7).AddHours(11), "Setiap Jumat"), (next.Start, next.Due, next.Repeat!.Text));
        // Batal menyelesaikan mengembalikan yang tadi sebagai tugas biasa, tanpa menggandakan jadwal berikutnya.
        book.SetDone(id, false, friday.AddHours(12));
        Assert.Equal(2, book.Open.Count);
        Assert.Null(book.Open.Single(t => t.Id == id).Repeat);
        book.SetDone(id, true, friday.AddHours(12));
        Assert.Equal(next.Id, Assert.Single(book.Open).Id);
    }

    [Fact]
    public void Tugas_yang_lama_terlewat_tidak_menumpuk()
    {
        var book = new TaskBook(_store);
        long timed = book.Add(QuickText.Task("vitamin setiap hari jam 8", Now), Now), day = book.Add(QuickText.Task("siram setiap hari", Now), Now);
        var later = Now.Date.AddDays(10).AddHours(7);
        book.SetDone(timed, true, later);
        book.SetDone(day, true, later);
        Assert.Equal([later.Date, later.Date.AddHours(8)], book.Open.Select(t => t.When!.Value));
        // Diselesaikan lebih awal: yang berikutnya tetap setelah jadwalnya sendiri.
        book.SetDone(book.Open[0].Id, true, later);
        Assert.Contains(book.Open, t => t.When == later.Date.AddDays(1));
    }

    [Fact]
    public void Mengubah_dan_memulihkan_menjaga_pengulangannya()
    {
        var book = new TaskBook(_store);
        long id = book.Add(QuickText.Task("senam setiap jumat jam 6", Now), Now);
        var item = book.Open[0];
        book.Update(id, QuickText.Task(TaskText.Editable(item).Replace("Senam", "Yoga"), Now), Now);
        Assert.Equal(("Yoga", "Setiap Jumat", item.Due), (book.Open[0].Title, book.Open[0].Repeat?.Text, book.Open[0].Due));
        book.Update(id, QuickText.Task("yoga setiap senin", Now), Now);
        Assert.Equal("Setiap Senin", book.Open[0].Repeat?.Text);
        var removed = book.Open[0];
        book.Delete(id);
        book.Restore(removed);
        Assert.Equal(removed, book.Open[0]);
        book.StopRepeating(id);
        Assert.Null(book.Open[0].Repeat);
        book.SetDone(id, true, Now);
        Assert.Empty(book.Open);
    }

    [Fact]
    public void Tugas_di_hari_kalender_yang_dipilih_mulai_dari_hari_itu()
    {
        var day = Now.Date.AddDays(3);
        Assert.Equal((day, true, "Setiap hari"), Of("siram tanaman setiap hari"));
        Assert.Equal((day.AddHours(7), false, "Setiap hari"), Of("lari setiap hari jam 7"));
        Assert.Equal((day, true, null), Of("beli susu"));

        (DateTime?, bool, string?) Of(string text) => QuickText.TaskOn(text, day, Now) is var t ? (t.Due, t.AllDay, t.Repeat?.Text) : default;
    }

    [Fact]
    public void Data_versi_lama_dibuka_tanpa_kehilangan_tugas()
    {
        string folder = Directory.CreateTempSubdirectory("lekuk-lama-").FullName, path = Path.Combine(folder, "data.db");
        try
        {
            using (var old = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                old.Open();
                using var command = old.CreateCommand();
                command.CommandText = """
                    CREATE TABLE task(id INTEGER PRIMARY KEY, title TEXT NOT NULL, start TEXT, due TEXT, all_day INTEGER NOT NULL, created TEXT NOT NULL, done TEXT, alerted TEXT NOT NULL, snooze TEXT);
                    CREATE TABLE water(id INTEGER PRIMARY KEY, at TEXT NOT NULL, ml INTEGER NOT NULL);
                    CREATE TABLE money(id INTEGER PRIMARY KEY, at TEXT NOT NULL, cents INTEGER NOT NULL, category TEXT NOT NULL, note TEXT NOT NULL);
                    CREATE TABLE note(id INTEGER PRIMARY KEY AUTOINCREMENT, text TEXT NOT NULL, updated TEXT NOT NULL);
                    CREATE TABLE power(at TEXT NOT NULL, percent INTEGER NOT NULL, plugged INTEGER NOT NULL);
                    INSERT INTO task(title, all_day, created, alerted) VALUES('Dari versi lama', 0, '2026-12-20T10:00:00', '2026-12-20T10:00:00');
                    PRAGMA user_version=2;
                    """;
                command.ExecuteNonQuery();
            }
            using var store = new Store(path);
            var item = Assert.Single(new TaskBook(store).Open);
            Assert.Equal(("Dari versi lama", (Repeat?)null), (item.Title, item.Repeat));
        }
        finally { Directory.Delete(folder, true); }
    }
}
