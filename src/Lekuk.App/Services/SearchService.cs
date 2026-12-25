using System.IO;
using Lekuk.App.Pages;
using Lekuk.Core;
using Lekuk.Core.Search;
using Lekuk.Windows;

namespace Lekuk.App;

/// <param name="IconPath">Ikon asli aplikasi atau berkas; bila null dipakai <paramref name="Glyph"/>.</param>
/// <param name="StaysOpen">Hasilnya dibuka di notch, jadi notch tidak ditutup dulu.</param>
public sealed record SearchResult(string Title, string Detail, string Glyph, Action Run, int Score, string? IconPath = null, bool StaysOpen = false);

/// <summary>Pencarian aplikasi, berkas, halaman, pengaturan, dan hitungan singkat.</summary>
public sealed class SearchService(AppServices app)
{
    private IReadOnlyList<InstalledApp> _apps = [];

    /// <summary>Menyiapkan daftar aplikasi sebelum pengguna selesai mengetik huruf pertama.</summary>
    public async Task PrepareAsync() => _apps = await app.Apps.GetAsync();

    public IReadOnlyList<SearchResult> Quick(string query)
    {
        var found = new List<SearchResult>();
        if (Calculator.Evaluate(query, Culture) is { } value)
        {
            string text = Calculator.Format(value, Culture);
            found.Add(new("= " + text, T("Enter untuk menyalin"), "\uE8EF", () => app.Shelf.Copy(text), 2000));
        }
        if (Exchange(query) is { } money) found.Add(money);
        if (SearchRank.Score(T("Salin teks dari layar"), query) is > 150 and var read) found.Add(new(T("Salin teks dari layar"), T("Tanpa internet"), "\uE8D2", () => _ = app.Capture.TextAsync(), read));
        foreach (var x in _apps)
            if (SearchRank.Score(x.Name, query) is > 0 and var score) found.Add(new(x.Name, T("Aplikasi"), "\uE71D", () => Shell.Open(x.Target), score + 20, x.Target));
        foreach (var id in Enum.GetValues<NotchPage>())
        {
            var page = PageCatalog.Get(id);
            if (id != NotchPage.Search && SearchRank.Score(T(page.Title), query) is > 150 and var score)
                found.Add(new(T(page.Title), T("Halaman HanzDeck"), page.Icon, () => app.OpenPage(id), score, StaysOpen: true));
        }
        foreach (string section in SettingsWindow.SectionTitles)
            if (SearchRank.Score(T(section), query) is > 150 and var score)
                found.Add(new(T(section), T("Pengaturan HanzDeck"), "\uE713", () => app.OpenSettings(section), score - 60));
        return [.. found.OrderByDescending(r => r.Score).Take(6)];
    }

    /// <summary>Konversi mata uang, atau keterangan selama kursnya diambil.</summary>
    private SearchResult? Exchange(string query)
    {
        var s = app.Settings.Current;
        if (!s.CurrencyOnline || Currency.Parse(query, Culture) is not { } ask) return null;
        app.Rates.Ensure();
        if (app.Rates.Rates is not { } rates)
            return new(app.Rates.HasFailed ? T("Kurs belum bisa diambil") : T("Mengambil kurs…"), app.Rates.HasFailed ? T("Periksa koneksi internet.") : "exchangerate-api.com", "\uE8C7", () => { }, 2000, StaysOpen: true);
        string home = s.CurrencyHome.Length > 0 ? s.CurrencyHome : Currency.Local(Culture);
        string from = ask.From.Length > 0 ? ask.From : home, to = ask.To.Length > 0 ? ask.To : from != home ? home : home == "USD" ? "EUR" : "USD";
        decimal? value;
        try { value = from == to ? null : rates.Convert(ask.Amount, from, to); }
        catch (OverflowException) { return null; }
        if (value is not { } result) return null;
        string text = Currency.Format(result, to, Culture);
        return new("= " + text, T("Kurs {0} dari exchangerate-api.com. Enter untuk menyalin", L.Date(rates.At.LocalDateTime, "d MMM")), "\uE8C7", () => app.Shelf.Copy(text), 2000);
    }

    public Task<IReadOnlyList<SearchResult>> FilesAsync(string query) => Task.Run<IReadOnlyList<SearchResult>>(() =>
        [.. FileSearch.Find(query, 8).Where(path => !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            .Select(path => new SearchResult(Path.GetFileName(path), Path.GetDirectoryName(path) ?? "", "\uE8A5", () => Shell.Open(path), Math.Max(100, SearchRank.Score(Path.GetFileName(path), query) - 40), path))]);

    /// <summary>Baris tetap di akhir hasil: tanya AI bila kuncinya ada, lalu cari di web.</summary>
    public IEnumerable<SearchResult> Elsewhere(string query)
    {
        if (query.Contains(' ') && app.Chat.IsReady)
            yield return new(T("Tanya {0}: \"{1}\"", app.Chat.Provider.Name, query), app.Chat.Model.Name, "\uE8F2", () => { app.OpenPage(NotchPage.Chat); app.Chat.Ask(query); }, 0, StaysOpen: true);
        yield return Web(query);
    }

    private static SearchResult Web(string query) =>
        new(T("Cari \"{0}\" di web", query), "google.com", "\uE774", () => Shell.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(query)), 0);
}
