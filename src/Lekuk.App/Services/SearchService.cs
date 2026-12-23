using System.IO;
using Lekuk.App.Pages;
using Lekuk.Core;
using Lekuk.Core.Search;
using Lekuk.Windows;

namespace Lekuk.App;

/// <param name="IconPath">Ikon asli aplikasi atau berkas; bila null dipakai <paramref name="Glyph"/>.</param>
public sealed record SearchResult(string Title, string Detail, string Glyph, Action Run, int Score, string? IconPath = null);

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
        foreach (var x in _apps)
            if (SearchRank.Score(x.Name, query) is > 0 and var score) found.Add(new(x.Name, T("Aplikasi"), "\uE71D", () => Shell.Open(x.Target), score + 20, x.Target));
        foreach (var id in Enum.GetValues<NotchPage>())
        {
            var page = PageCatalog.Get(id);
            if (id != NotchPage.Search && SearchRank.Score(T(page.Title), query) is > 150 and var score)
                found.Add(new(T(page.Title), T("Halaman Lekuk"), page.Icon, () => app.OpenPage(id), score));
        }
        foreach (string section in SettingsWindow.SectionTitles)
            if (SearchRank.Score(T(section), query) is > 150 and var score)
                found.Add(new(T(section), T("Pengaturan Lekuk"), "\uE713", () => app.OpenSettings(section), score - 60));
        return [.. found.OrderByDescending(r => r.Score).Take(6)];
    }

    public Task<IReadOnlyList<SearchResult>> FilesAsync(string query) => Task.Run<IReadOnlyList<SearchResult>>(() =>
        [.. FileSearch.Find(query, 8).Where(path => !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            .Select(path => new SearchResult(Path.GetFileName(path), Path.GetDirectoryName(path) ?? "", "\uE8A5", () => Shell.Open(path), Math.Max(100, SearchRank.Score(Path.GetFileName(path), query) - 40), path))]);

    public static SearchResult Web(string query) =>
        new(T("Cari \"{0}\" di web", query), "google.com", "\uE774", () => Shell.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(query)), 0);
}
