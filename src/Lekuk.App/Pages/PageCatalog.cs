using Lekuk.Core;

namespace Lekuk.App.Pages;

public sealed record PageInfo(NotchPage Id, string Title, string Icon, Func<AppServices, PageView> Create);

public static class PageCatalog
{
    private static readonly PageInfo[] All =
    [
        new(NotchPage.Home, "Beranda", "\uE80F", a => new HomePage(a)),
        new(NotchPage.Music, "Musik", "\uE8D6", a => new MusicPage(a)),
        new(NotchPage.Timer, "Waktu", "\uE916", a => new TimerPage(a)),
        new(NotchPage.Shelf, "Rak", "\uE8C8", a => new ShelfPage(a)),
        new(NotchPage.Ai, "AI coding", "\uE943", a => new AiPage(a)),
        new(NotchPage.System, "Sistem", "\uE9D9", a => new SystemPage(a)),
    ];

    public static PageInfo Get(NotchPage id) => All.First(p => p.Id == id);
}
