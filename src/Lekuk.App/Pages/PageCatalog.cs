using Lekuk.Core;

namespace Lekuk.App.Pages;

public sealed record PageInfo(NotchPage Id, string Title, string Icon, Func<AppServices, PageView> Create);

public static class PageCatalog
{
    private static readonly PageInfo[] All =
    [
        new(NotchPage.Home, "Beranda", "\uE80F", a => new HomePage(a)),
        new(NotchPage.Today, "Hari ini", "\uE706", a => new TodayPage(a)),
        new(NotchPage.Control, "Pusat Kontrol", "\uE9E9", a => new ControlPage(a)),
        new(NotchPage.Search, "Cari", "\uE721", a => new SearchPage(a)),
        new(NotchPage.Chat, "Tanya AI", "\uE8F2", a => new ChatPage(a)),
        new(NotchPage.Translate, "Terjemahan", "\uE8C1", a => new TranslatePage(a)),
        new(NotchPage.Music, "Musik", "\uE8D6", a => new MusicPage(a)),
        new(NotchPage.Timer, "Waktu", "\uE916", a => new TimerPage(a)),
        new(NotchPage.Tasks, "Tugas", "\uE9D5", a => new TasksPage(a)),
        new(NotchPage.Notes, "Catatan", "\uE70B", a => new NotesPage(a)),
        new(NotchPage.Calendar, "Kalender", "\uE787", a => new CalendarPage(a)),
        new(NotchPage.Water, "Air minum", "\uEB42", a => new WaterPage(a)),
        new(NotchPage.Shelf, "Rak", "\uE8C8", a => new ShelfPage(a)),
        new(NotchPage.Prayer, "Ibadah", "\uE823", a => new PrayerPage(a)),
        new(NotchPage.Weather, "Cuaca", "\uE753", a => new WeatherPage(a)),
        new(NotchPage.Reminders, "Pengingat", "\uEA8F", a => new RemindersPage(a)),
        new(NotchPage.Notifications, "Notifikasi", "\uE91C", a => new NotificationsPage(a)),
        new(NotchPage.Money, "Keuangan", "\uE8C7", a => new MoneyPage(a)),
        new(NotchPage.Prompter, "Prompter", "\uE8E4", a => new PrompterPage(a)),
        new(NotchPage.Color, "Kamera warna", "\uE790", a => new ColorPage(a)),
        new(NotchPage.Ai, "AI coding", "\uE943", a => new AiPage(a)),
        new(NotchPage.System, "Sistem", "\uE9D9", a => new SystemPage(a)),
    ];

    public static PageInfo Get(NotchPage id) => All.First(p => p.Id == id);
}
