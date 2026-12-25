using Lekuk.Core.Docking;

namespace Lekuk.Core;

/// <summary>Susunan pengaturan siap pakai. Data, lokasi, aplikasi tersemat, dan widget pengguna tidak disentuh.</summary>
/// <param name="Note">Penjelasan singkat tentang yang berubah.</param>
public sealed record SettingsPreset(string Name, string Note, Action<AppSettings> Change)
{
    public static readonly SettingsPreset[] All =
    [
        new("Mirip macOS", "Dock kaca dan bar atas menyala, taskbar Windows disembunyikan.", s =>
        {
            (s.Theme, s.Style, s.DockOn, s.DockHideTaskbar, s.BarOn) = (NotchTheme.Dark, NotchStyle.Attached, true, true, true);
            (s.DockLayout, s.DockPlace, s.DockSize, s.DockMagnify, s.DockSpacing, s.DockMargin, s.DockCorner) = (DockLayout.Modern, DockPlace.Center, 48, 150, 6, 8, 22);
            (s.DockBlur, s.DockOpacity, s.DockLabels, s.DockRunning, s.DockHiding, s.DockSpace) = (70, 45, false, true, DockHiding.Never, DockSpace.Reserve);
            (s.BarColor, s.BarOpacity, s.BarHeight) = ("", 40, 30);
        }),
        new("Minimalis", "Notch hanya menampilkan jam. Dock, bar atas, dan Stage Manager dimatikan.", s =>
        {
            (s.NotchMinimal, s.ThinLogo, s.NavOnHover, s.ShowMusicInBar, s.AlertStyle) = (true, false, true, false, AlertStyle.Line);
            (s.DockOn, s.DockHideTaskbar, s.BarOn, s.StageOn) = (false, false, false, false);
        }),
        new("Produktif", "Tugas, kalender, timer, dan catatan didahulukan. Cincin status menghitung tugas yang selesai.", s =>
        {
            (s.LeftSlot, s.CenterSlot, s.RightSlot, s.Ring, s.HomeWide, s.TaskAlerts) = (IdleSlot.Clock, IdleSlot.Tasks, IdleSlot.Battery, StatusRing.Tasks, true, true);
            s.Pages = First(s.Pages, NotchPage.Home, NotchPage.Tasks, NotchPage.Calendar, NotchPage.Timer, NotchPage.Notes, NotchPage.Shelf, NotchPage.Search);
        }),
        new("Ibadah", "Jadwal salat, kalender Hijriah, dan pengingatnya didahulukan.", s =>
        {
            (s.LeftSlot, s.RightSlot, s.PrayerAlerts, s.PrayerInBar, s.PrayerPauseMusic, s.StandbyPrayer) = (IdleSlot.Clock, IdleSlot.Date, true, true, true, true);
            if (s.PrayerEarlyMinutes == 0) s.PrayerEarlyMinutes = 10;
            s.Pages = First(s.Pages, NotchPage.Home, NotchPage.Prayer, NotchPage.Calendar, NotchPage.Weather, NotchPage.Reminders);
        }),
        new("PC ringan", "Animasi singkat 30 FPS, tanpa kaca buram, pembesaran ikon, dan hiasan bergerak.", s =>
        {
            (s.Fps, s.FastAnimation, s.DockMaterial, s.BarMaterial, s.DockMagnify) = (30, true, DockMaterial.Flat, DockMaterial.Flat, 100);
            (s.StageOn, s.FloatingLyrics, s.LyricsGlow, s.WallpaperRotation) = (false, false, false, Desk.WallpaperRotation.Off);
        }),
    ];

    public void Apply(AppSettings s)
    {
        // Mulai dari keadaan yang sama, supaya hasilnya tidak bergantung pada susunan sebelumnya.
        var plain = new AppSettings();
        (s.NotchMinimal, s.PeekMinutes, s.ThinLogo, s.IdleEyes, s.NavOnHover, s.FastAnimation, s.Fps) = (false, 0, true, false, false, false, null);
        (s.LeftSlot, s.CenterSlot, s.RightSlot, s.Ring, s.RingPercent, s.HomeWide) = (plain.LeftSlot, plain.CenterSlot, plain.RightSlot, StatusRing.None, false, false);
        (s.ShowMusicInBar, s.AlertStyle, s.SurfaceFill, s.SurfaceGrain, s.DockMaterial, s.BarMaterial) = (true, AlertStyle.Card, SurfaceFill.Plain, 0, DockMaterial.Glass, DockMaterial.Glass);
        s.LyricsGlow = true;
        s.Pages = [.. plain.Pages.Where(s.Pages.Contains)];
        Change(s);
        s.Normalize();
    }

    /// <summary>Halaman ini di depan dan tampil; sisanya menyusul dengan urutan semula.</summary>
    private static NotchPage[] First(NotchPage[] pages, params NotchPage[] first) => [.. first, .. pages.Except(first)];
}
