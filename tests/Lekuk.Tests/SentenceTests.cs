using System.Globalization;
using System.Text.Json;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.Tests;

/// <summary>Kalimat contoh setiap bahasa di Data/kalimat.*.json dibaca dengan "sekarang" Kamis, 24 Desember 2026 pukul 14.05.</summary>
[Collection("Bahasa")]
public class SentenceTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 24, 14, 5, 0);
    private static string Data(string code) => Path.Combine(AppContext.BaseDirectory, "Data", $"kalimat.{code}.json");

    public static TheoryData<string> Languages => [.. L.All.Select(l => l.Code).Where(c => QuickWords.Load(c) is not null)];

    public void Dispose() => L.Use(AppLanguage.Indonesian, CultureInfo.GetCultureInfo("en-US"));

    private static void Use(string code) => L.Use(L.All.First(l => l.Code == code).Id, CultureInfo.GetCultureInfo("en-US"));

    [Theory]
    [MemberData(nameof(Languages))]
    public void Kalimat_biasa_terbaca(string code)
    {
        Use(code);
        var wrong = new List<string>();
        foreach (var x in JsonDocument.Parse(File.ReadAllText(Data(code))).RootElement.EnumerateArray())
        {
            string? Read(string name) => x.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            string text = Read("text")!, actual, expected;
            switch (Read("type"))
            {
                case "task":
                    var task = QuickText.Task(text, Now);
                    (expected, actual) = ($"{Read("title")}|{Read("start")}|{Read("due")}", $"{task.Title}|{Show(task.Start, false)}|{Show(task.Due, task.AllDay)}");
                    break;
                case "reminder":
                    var reminder = QuickText.Reminder(text);
                    expected = Read("title") is null ? "tidak ada" : $"{Read("title")}|{(x.TryGetProperty("every", out var every) ? every.GetInt32() : 0)}|{Read("at")}";
                    actual = reminder is null ? "tidak ada" : $"{reminder.Text}|{reminder.EveryMinutes}|{reminder.At?.ToString("HH:mm", CultureInfo.InvariantCulture)}";
                    break;
                default:
                    var money = QuickText.Money(text);
                    expected = x.TryGetProperty("amount", out var amount) ? $"{Number(amount.GetDecimal())}|{Read("category")}|{Read("note")}" : "tidak ada";
                    actual = money is null ? "tidak ada" : $"{Number(money.Amount)}|{money.Category}|{money.Note}";
                    break;
            }
            if (expected != actual) wrong.Add($"{text}\n    harus {expected}\n    dapat {actual}");
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
        static string? Show(DateTime? t, bool day) => t?.ToString(day ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        static string Number(decimal n) => n.ToString("0.##", CultureInfo.InvariantCulture);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Tanggal_dan_hari_yang_ditulis_Lekuk_bisa_dibaca_lagi(string code)
    {
        Use(code);
        for (int month = 1; month <= 12; month++)
        {
            var due = new DateTime(2027, month, 15, 9, 30, 0);
            foreach (var (start, end, allDay) in new[] { ((DateTime?)null, (DateTime?)due.Date, true), (null, due, false), (due, null, false), (due, due.AddMinutes(75), false) })
            {
                var item = new TaskItem(1, "Abc", start, end, allDay, Now, null, Now, null);
                Assert.Equal(new QuickTask("Abc", start, end, allDay), QuickText.Task(TaskText.Editable(item), Now));
            }
        }
        for (var day = Now.Date.AddDays(1); day <= Now.Date.AddDays(7); day = day.AddDays(1))
            Assert.Equal(new QuickTask("Abc", null, day, true), QuickText.Task("Abc " + day.ToString("dddd", L.Culture), Now));
    }

    [Theory]
    [InlineData("en", "en-US", "Thursday, December 24", "Dec 24", "$1,250.50")]
    [InlineData("en", "en-GB", "Thursday, 24 December", "24 Dec", "$1,250.50")]
    [InlineData("id", "id-ID", "Kamis, 24 Desember", "24 Des", "$1.250,50")]
    [InlineData("pl", "pl-PL", "czwartek, 24 grudnia", "24 gru", "1\u00A0250,50\u00A0$")]
    public void Tanggal_dan_uang_mengikuti_kebiasaan_bahasanya(string code, string region, string day, string shortDay, string money)
    {
        L.Use(L.All.First(l => l.Code == code).Id, CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo(region));
        Assert.Equal((day, shortDay, money), (L.Date(Now, "dddd, d MMMM"), L.Date(Now, "d MMM"), MoneyBook.Format(1250.5m, "$")));
    }

    [Fact]
    public void Tanggal_selalu_Masehi()
    {
        L.Use(AppLanguage.Arabic, CultureInfo.GetCultureInfo("ar-SA"), CultureInfo.GetCultureInfo("ar-SA"));
        Assert.Equal("2026", Now.ToString("yyyy", L.Culture));
        Assert.Equal("20261224", Now.ToString("yyyyMMdd", L.Gregorian(CultureInfo.GetCultureInfo("th-TH"))));
    }

    [Theory]
    [InlineData("ID", "Rp", DayOfWeek.Monday, PrayerMethod.Kemenag, false)]
    [InlineData("MY", "RM", DayOfWeek.Monday, PrayerMethod.Jakim, false)]
    [InlineData("US", "$", DayOfWeek.Sunday, PrayerMethod.NorthAmerica, true)]
    [InlineData("PL", "zł", DayOfWeek.Monday, PrayerMethod.MuslimWorldLeague, false)]
    [InlineData("TR", "₺", DayOfWeek.Monday, PrayerMethod.Turkey, false)]
    [InlineData("??", "Rp", DayOfWeek.Monday, PrayerMethod.Kemenag, false)] // tidak dikenal: bawaannya tetap
    public void Nilai_awal_mengikuti_negaranya(string country, string currency, DayOfWeek week, PrayerMethod prayer, bool fahrenheit)
    {
        var s = new AppSettings();
        HomeCountry.Apply(s, country);
        Assert.Equal((currency, week, prayer, fahrenheit), (s.Currency, s.WeekStart, s.PrayerMethod, s.Fahrenheit));
        Assert.Equal(currency, s.Clone().Currency);
    }

    [Fact]
    public void Kalender_hari_libur_menurut_negara()
    {
        Assert.Contains("id.indonesian%23holiday", HomeCountry.Holidays("ID"));
        Assert.Null(HomeCountry.Holidays("AQ"));
        Assert.Equal("Indonesia", HomeCountry.Name("ID"));
    }
}
