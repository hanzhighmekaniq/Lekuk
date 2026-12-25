namespace Lekuk.Core.Daily;

public enum HolidayKind { National, Leave, International }
public readonly record struct Holiday(string Name, HolidayKind Kind);

/// <summary>Libur Indonesia dan pilihan hari peringatan PBB. Peringatan bukan hari libur.</summary>
public static class HolidayCalendar
{
    // SKB tiga menteri, termasuk cuti bersama.
    // https://www.kemenkopmk.go.id/pemerintah-tetapkan-17-hari-libur-nasional-dan-8-hari-cuti-bersama-tahun-2026
    // https://data-jdih.menpan.go.id/dokumen/2026skb002.pdf
    private static readonly Dictionary<int, string> Fixed = new()
    {
        [101] = "Tahun Baru", [501] = "Hari Buruh Internasional", [601] = "Hari Lahir Pancasila",
        [817] = "Hari Kemerdekaan RI", [1225] = "Natal"
    };

    private static readonly Dictionary<int, string> National = new()
    {
        [20260116] = "Isra Mikraj", [20260217] = "Tahun Baru Imlek", [20260319] = "Nyepi",
        [20260321] = "Idulfitri", [20260322] = "Idulfitri", [20260403] = "Wafat Yesus Kristus",
        [20260405] = "Paskah", [20260514] = "Kenaikan Yesus Kristus", [20260527] = "Iduladha",
        [20260531] = "Waisak", [20260616] = "Tahun Baru Islam", [20260825] = "Maulid Nabi Muhammad",
        [20270105] = "Isra Mikraj", [20270206] = "Tahun Baru Imlek", [20270308] = "Nyepi",
        [20270310] = "Idulfitri", [20270311] = "Idulfitri", [20270326] = "Wafat Yesus Kristus",
        [20270328] = "Paskah", [20270506] = "Kenaikan Yesus Kristus", [20270517] = "Iduladha",
        [20270520] = "Waisak", [20270606] = "Tahun Baru Islam", [20270815] = "Maulid Nabi Muhammad",
        [20271226] = "Isra Mikraj"
    };

    private static readonly Dictionary<int, string> Leave = new()
    {
        [20260216] = "Tahun Baru Imlek", [20260318] = "Nyepi", [20260320] = "Idulfitri",
        [20260323] = "Idulfitri", [20260324] = "Idulfitri", [20260515] = "Kenaikan Yesus Kristus",
        [20260528] = "Iduladha", [20261224] = "Natal",
        [20270205] = "Tahun Baru Imlek", [20270309] = "Idulfitri", [20270312] = "Idulfitri",
        [20270315] = "Idulfitri", [20270325] = "Wafat Yesus Kristus", [20270518] = "Iduladha",
        [20270519] = "Waisak", [20271224] = "Natal"
    };

    // https://www.un.org/en/observances/list-days-weeks
    private static readonly Dictionary<int, string> Observances = new()
    {
        [124] = "Hari Pendidikan Internasional", [204] = "Hari Persaudaraan Manusia Internasional",
        [221] = "Hari Bahasa Ibu Internasional", [308] = "Hari Perempuan Internasional",
        [320] = "Hari Kebahagiaan Internasional", [322] = "Hari Air Sedunia", [407] = "Hari Kesehatan Sedunia",
        [422] = "Hari Bumi", [423] = "Hari Buku dan Hak Cipta Sedunia", [515] = "Hari Keluarga Internasional",
        [605] = "Hari Lingkungan Hidup Sedunia", [608] = "Hari Laut Sedunia", [711] = "Hari Kependudukan Sedunia",
        [730] = "Hari Persahabatan Internasional", [812] = "Hari Pemuda Internasional",
        [908] = "Hari Aksara Internasional", [921] = "Hari Perdamaian Internasional",
        [1005] = "Hari Guru Sedunia", [1016] = "Hari Pangan Sedunia", [1024] = "Hari PBB",
        [1120] = "Hari Anak Sedunia", [1201] = "Hari AIDS Sedunia", [1203] = "Hari Disabilitas Internasional",
        [1210] = "Hari Hak Asasi Manusia"
    };

    public static IEnumerable<Holiday> On(DateTime day, bool indonesia = true, bool international = true)
    {
        int md = day.Month * 100 + day.Day, ymd = day.Year * 10000 + md;
        if (indonesia)
        {
            if (Fixed.TryGetValue(md, out string? name) || National.TryGetValue(ymd, out name))
                yield return new(name, HolidayKind.National);
            if (Leave.TryGetValue(ymd, out string? leave)) yield return new(leave, HolidayKind.Leave);
        }
        if (international && Observances.TryGetValue(md, out string? title)) yield return new(title, HolidayKind.International);
    }
}
