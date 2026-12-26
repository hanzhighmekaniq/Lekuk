using System.Text.Json.Serialization;
using Lekuk.Core.Chat;
using Lekuk.Core.Control;
using Lekuk.Core.Daily;
using Lekuk.Core.Desk;
using Lekuk.Core.Docking;
using Lekuk.Core.Widgets;

namespace Lekuk.Core;

public enum NotchTheme { Windows, Dark, Light, Custom }
/// <summary>Tema bagian lain seperti Dock; Same berarti sama dengan notch.</summary>
public enum PartTheme { Same, Dark, Light }
public enum StartLogo { Lekuk, Windows, Grid, Image }
public enum NotchStyle { Attached, Floating }
/// <summary>Glass memakai wallpaper yang diburamkan.</summary>
public enum NotchBackdrop { Plain, Glass }
public enum EyeStyle { Glow, Classic }
/// <summary>Latar lirik melayang; None hanya hurufnya.</summary>
public enum LyricsBack { None, Glass, Solid }
public enum LyricsInk { White, Accent, Cover }
/// <summary>Kapan sampul dan tombol musik tampil di atas lirik melayang.</summary>
public enum LyricsHeader { Hover, Always, Never }
public enum IdleSlot { Empty, Clock, Date, Battery, Cpu, Ram, Tasks, Water, Temperature, Gpu, GpuTemperature }
public enum StatusRing { None, Battery, Water, Tasks }
public enum NotchPage { Home, Today, Control, Search, Chat, Translate, Music, Timer, Tasks, Notes, Calendar, Water, Shelf, Prayer, Weather, Reminders, Notifications, Money, Prompter, Color, Ai, System }
public enum MusicStyle { Cover, Cassette }
public enum PomodoroStyle { Blocks, Wheel }
public enum ShelfStyle { Bento, Classic }
public enum WaterStyle { Ring, Classic }
public enum WorshipMode { Prayer, Custom }
public enum PrayerStyle { Sky, Ring }
/// <summary>Takbir hanya memutar awal berkas azan; File memutar seluruhnya.</summary>
public enum PrayerSound { Tone, Takbir, File, None }
public enum AlertStyle { Card, Line }
public enum AlertDuration { Short, Normal, Long }

/// <param name="Glyph">Ikon dari huruf ikon Windows; null berarti memakai ikon asli tujuannya.</param>
public sealed record ShortcutItem(string Name, string Target, string? Glyph = null);

/// <summary>Model pilihan pengguna untuk satu penyedia AI.</summary>
public sealed record ChatPick(ChatProvider Provider, string Id, string Name);

/// <summary>
/// Semua pengaturan pengguna. <see cref="Normalize"/> menjaga nilainya tetap wajar.
/// Array selalu diganti utuh, tidak diubah di tempat, supaya <see cref="Clone"/> aman dibaca thread lain.
/// </summary>
public sealed class AppSettings
{
    /// <summary>0 berarti otomatis menurut lebar layar.</summary>
    public static readonly int[] ScaleChoices = [0, 100, 115, 130, 150];
    public static readonly int[] FpsChoices = [30, 60, 120, 144];
    public static readonly string[] AccentChoices = ["#34C759", "#0A84FF", "#FF9F0A", "#FF6482", "#BF5AF2"];
    /// <summary>Semuanya cukup terang untuk teks gelap.</summary>
    public static bool IsHexColor(string? text) => text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit);

    public static readonly string[] CardColors = ["", "#FFD666", "#FFB37A", "#FF9BAE", "#D3A6FF", "#8FC4FF", "#8FE0B0"];
    public const int MaxWidgets = 24;

    public AppLanguage Language { get; set; } = AppLanguage.Windows;
    public ClockStyle Clock { get; set; } = ClockStyle.Auto;

    public NotchTheme Theme { get; set; } = NotchTheme.Dark;
    public string Accent { get; set; } = AccentChoices[0];
    public NotchStyle Style { get; set; } = NotchStyle.Attached;
    public NotchBackdrop Backdrop { get; set; } = NotchBackdrop.Plain;
    public int GlassBlur { get; set; } = 60;
    /// <summary>Kepekatan warna di atas kaca; dinaikkan sendiri bila teksnya jadi sulit dibaca.</summary>
    public int GlassTint { get; set; } = 45;
    public int TopMargin { get; set; } = 8;
    public int ClosedHeight { get; set; } = 34;
    public int OpacityPercent { get; set; } = 100;
    public int ScalePercent { get; set; }
    /// <summary>Warna latar untuk tema sendiri, dan warna kedua untuk gradien penuh.</summary>
    public string SurfaceColor { get; set; } = "#16213A";
    public string SurfaceColor2 { get; set; } = "#3A1C5C";
    public SurfaceFill SurfaceFill { get; set; } = SurfaceFill.Plain;
    public int SurfaceGrain { get; set; }

    /// <summary>Nama perangkat layar tempat notch berada; kosong berarti layar utama.</summary>
    public string NotchMonitor { get; set; } = "";
    /// <summary>Geseran dari tengah layar, dalam piksel tanpa skala.</summary>
    public int NotchOffset { get; set; }
    public bool NotchLocked { get; set; } = true;
    /// <summary>Hanya jam saat tertutup.</summary>
    public bool NotchMinimal { get; set; }
    /// <summary>Tiap sekian menit notch minimal melebar sebentar, dan notch biasa membuka halaman pertamanya; 0 berarti tidak.</summary>
    public int PeekMinutes { get; set; }
    /// <summary>Logo kecil di notch tipis dan notch minimal.</summary>
    public bool ThinLogo { get; set; } = true;
    public bool IdleEyes { get; set; }
    public EyeStyle EyeStyle { get; set; } = EyeStyle.Glow;
    public bool EyesFollow { get; set; } = true;
    /// <summary>Terpejam selama kolom kata sandi dipakai.</summary>
    public bool EyesShy { get; set; } = true;
    /// <summary>Sapaan singkat di notch setelah Lekuk dimulai.</summary>
    public bool Greeting { get; set; } = true;
    /// <summary>Sematan yang bertahan setelah Lekuk dimulai ulang.</summary>
    public bool KeepOpen { get; set; }

    public IdleSlot LeftSlot { get; set; } = IdleSlot.Clock;
    public IdleSlot CenterSlot { get; set; } = IdleSlot.Empty;
    public IdleSlot RightSlot { get; set; } = IdleSlot.Battery;
    public StatusRing Ring { get; set; } = StatusRing.None;
    public bool RingPercent { get; set; }

    public NotchTrigger Trigger { get; set; } = NotchTrigger.Hover;
    public bool RememberLastPage { get; set; } = true;
    public NotchPage LastPage { get; set; } = NotchPage.Home;
    public FullscreenMode Fullscreen { get; set; } = FullscreenMode.Hide;
    /// <summary>Layar penuh di peramban, misalnya video, diperlakukan sama.</summary>
    public bool FullscreenBrowsers { get; set; } = true;
    public bool ThinOnSplit { get; set; }
    /// <summary>Notch tipis melebar sebentar tiap sekian menit; 0 berarti tidak.</summary>
    public int GlanceMinutes { get; set; }
    /// <summary>Dari versi lama, hanya dibaca.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? HideOnFullscreen { get; set; }
    /// <summary>Ikon halaman baru tampil saat bagian atas notch ditunjuk.</summary>
    public bool NavOnHover { get; set; }
    public bool FastAnimation { get; set; }

    /// <summary>Halaman yang tampil, sesuai urutan.</summary>
    public NotchPage[] Pages { get; set; } = Enum.GetValues<NotchPage>();
    /// <summary>Halaman yang sudah pernah dikenal file ini; halaman baru dari pembaruan ditambahkan otomatis.</summary>
    public NotchPage[] KnownPages { get; set; } = Enum.GetValues<NotchPage>();

    public bool ShowAiInBar { get; set; } = true;
    public bool PeekWhenAttention { get; set; } = true;
    public bool PeekWhenDone { get; set; } = true;

    public bool ShowMusicInBar { get; set; } = true;
    /// <summary>Baris yang sedang dinyanyikan menggantikan judul lagu di notch tertutup.</summary>
    public bool LyricsInBar { get; set; } = true;
    /// <summary>Lirik menyala bertahap seperti karaoke, dan latar notch mengikuti warna sampul.</summary>
    public bool LyricsGlow { get; set; } = true;
    public MusicStyle MusicStyle { get; set; } = MusicStyle.Cover;
    public bool LyricsOnline { get; set; } = true;
    public int LyricsOffsetMs { get; set; }
    public bool FloatingLyrics { get; set; }
    public bool FloatingLyricsLocked { get; set; }
    public double? FloatingLyricsX { get; set; }
    public double? FloatingLyricsY { get; set; }
    public LyricsBack LyricsBack { get; set; } = LyricsBack.None;
    public int LyricsBackOpacity { get; set; } = 70;
    public LyricsInk LyricsInk { get; set; } = LyricsInk.White;
    public LyricsHeader LyricsHeader { get; set; } = LyricsHeader.Hover;
    /// <summary>Baris yang tampil sekaligus.</summary>
    public int LyricsLines { get; set; } = 5;
    public int LyricsSize { get; set; } = 28;
    public int LyricsWidth { get; set; } = 720;
    public bool LyricsCentered { get; set; } = true;
    /// <summary>Baris yang tidak dinyanyikan diburamkan.</summary>
    public bool LyricsBlur { get; set; } = true;
    public string MusicWebUrl { get; set; } = "";

    /// <summary>Dua widget di halaman Hari ini.</summary>
    public WidgetKind[] TodayWidgets { get; set; } = [WidgetKind.Weather, WidgetKind.Prayer];

    public bool HomeWide { get; set; }
    public ShortcutItem[] Shortcuts { get; set; } =
    [
        new("File", "explorer.exe", "\uE8B7"), new("Kalkulator", "calc.exe", "\uE8EF"), new("Windows", "ms-settings:", "\uE770"),
    ];

    public bool ShowTimerInBar { get; set; } = true;
    public PomodoroStyle PomodoroStyle { get; set; } = PomodoroStyle.Blocks;
    public int PomodoroFocus { get; set; } = 25;
    public int PomodoroShort { get; set; } = 5;
    public int PomodoroLong { get; set; } = 15;
    public int PomodoroLongEvery { get; set; } = 4;
    public bool PomodoroAutoNext { get; set; } = true;
    public bool PomodoroSound { get; set; } = true;
    /// <summary>Selain di notch, juga sebagai notifikasi Windows.</summary>
    public bool PomodoroDesktop { get; set; }

    public bool ClipboardEnabled { get; set; } = true;
    public int ClipboardLimit { get; set; } = 30;
    public bool ClipboardImages { get; set; } = true;
    public bool ClipboardPasteOnClick { get; set; }
    public ShelfStyle ShelfStyle { get; set; } = ShelfStyle.Bento;
    public bool ShelfStartEmpty { get; set; }

    public bool TaskAlerts { get; set; } = true;
    /// <summary>Jam pengingat untuk tugas seharian.</summary>
    public int TaskMorningHour { get; set; } = 8;

    public CalendarSource[] Calendars { get; set; } = [];
    public DayOfWeek WeekStart { get; set; } = DayOfWeek.Monday;
    public bool IndonesianHolidays { get; set; } = true;
    public bool InternationalDays { get; set; } = true;
    public bool CalendarWeekView { get; set; }
    /// <summary>0 berarti tanpa pengingat acara.</summary>
    public int EventAlertMinutes { get; set; } = 10;

    public int WaterGoal { get; set; } = 2000;
    public int WaterGlass { get; set; } = 250;
    public bool WaterRemind { get; set; }
    public int WaterInterval { get; set; } = 60;
    public int WaterFrom { get; set; } = 8;
    public int WaterTo { get; set; } = 21;
    public bool WaterRepeat { get; set; }
    public bool WaterDesktop { get; set; }
    public WaterStyle WaterStyle { get; set; } = WaterStyle.Ring;

    /// <summary>Kota untuk jadwal salat, dan untuk cuaca bila kota cuaca tidak diisi.</summary>
    public Place? Place { get; set; }
    public Place? WeatherPlace { get; set; }
    /// <summary>Kotanya mengikuti lokasi perangkat, misalnya saat bepergian.</summary>
    public bool PlaceAuto { get; set; }
    public bool Fahrenheit { get; set; }

    public WorshipMode Worship { get; set; } = WorshipMode.Prayer;
    public PrayerMethod PrayerMethod { get; set; } = PrayerMethod.Kemenag;
    public bool HanafiAsr { get; set; }
    /// <summary>Koreksi menit menurut urutan <see cref="Prayer"/>.</summary>
    public int[] PrayerCorrections { get; set; } = new int[7];
    public int HijriCorrection { get; set; }
    public PrayerStyle PrayerStyle { get; set; } = PrayerStyle.Sky;
    public CustomTime[] CustomTimes { get; set; } = [];
    public bool PrayerAlerts { get; set; } = true;
    public int PrayerEarlyMinutes { get; set; } = 10;
    public bool PrayerInBar { get; set; } = true;
    public PrayerSound PrayerSound { get; set; } = PrayerSound.Tone;
    public string PrayerSoundFile { get; set; } = "";
    public int PrayerVolume { get; set; } = 70;
    /// <summary>Panjang bagian awal berkas azan yang diputar untuk pilihan takbir.</summary>
    public int PrayerTakbirSeconds { get; set; } = 15;
    /// <summary>Pengingatnya juga diucapkan.</summary>
    public bool PrayerVoice { get; set; }
    public bool PrayerPauseMusic { get; set; } = true;

    public string Currency { get; set; } = "Rp";

    public ControlModule[] ControlModules { get; set; } = Enum.GetValues<ControlModule>();
    public ControlModule[] KnownModules { get; set; } = Enum.GetValues<ControlModule>();
    public ControlSize ControlSize { get; set; } = ControlSize.Medium;
    /// <summary>Kepekatan ubin Pusat Kontrol.</summary>
    public int ControlOpacity { get; set; } = 100;

    public bool HudVolume { get; set; } = true;
    /// <summary>Mengambil alih tombol volume supaya indikator bawaan Windows tidak ikut muncul.</summary>
    public bool HudReplaceWindows { get; set; }
    public bool HudBrightness { get; set; } = true;
    public bool HudPower { get; set; } = true;
    public bool HudNetwork { get; set; } = true;
    public bool HudHeadset { get; set; } = true;
    public bool HeadsetPausesMusic { get; set; } = true;
    public bool HudCapsLock { get; set; } = true;

    public Hotkey[] Hotkeys { get; set; } = Hotkey.Defaults;

    public bool CaptureCopy { get; set; } = true;
    public bool CaptureSave { get; set; } = true;
    /// <summary>Kosong berarti folder Screenshots bawaan Windows.</summary>
    public string CaptureFolder { get; set; } = "";
    public bool CaptureShowsNotch { get; set; }

    public bool WindowsNotifications { get; set; }
    public bool BackupOn { get; set; } = true;
    /// <summary>Kosong berarti folder cadangan di dalam folder data.</summary>
    public string BackupFolder { get; set; } = "";
    public bool NotificationPreview { get; set; } = true;
    public bool NotificationPopups { get; set; } = true;
    /// <summary>Nama aplikasi yang notifikasinya tidak dimunculkan.</summary>
    public string[] MutedApps { get; set; } = [];

    public bool SearchFiles { get; set; } = true;
    /// <summary>Kurs diambil dari internet saat konversi diketik.</summary>
    public bool CurrencyOnline { get; set; } = true;
    /// <summary>Kode mata uang tujuan; kosong berarti menurut wilayah Windows.</summary>
    public string CurrencyHome { get; set; } = "";

    public ChatProvider ChatProvider { get; set; } = ChatProvider.Claude;
    public ChatPick[] ChatModels { get; set; } = [];
    /// <summary>Petunjuk tambahan yang ikut dikirim ke AI.</summary>
    public string ChatInstructions { get; set; } = "";
    /// <summary>Kode bahasa tujuan terjemahan; kosong berarti bahasa tampilan.</summary>
    public string TranslateTo { get; set; } = "";
    /// <summary>Menerjemahkan sendiri saat berhenti mengetik, bukan setelah Enter.</summary>
    public bool TranslateLive { get; set; }

    public bool WidgetsOn { get; set; }
    public Widget[] Widgets { get; set; } = [];
    public int WidgetOpacity { get; set; } = 90;
    public bool WidgetsOnTop { get; set; }
    public bool WidgetsLocked { get; set; }
    public bool WidgetsSnap { get; set; } = true;
    /// <summary>Jarak widget dari tepi layar.</summary>
    public int WidgetMargin { get; set; } = 16;

    /// <summary>Lekuk yang mengatur wallpaper; mati lagi bila pengguna menggantinya lewat Windows.</summary>
    public bool WallpaperOn { get; set; }
    public WallpaperKind WallpaperKind { get; set; } = WallpaperKind.Gradient;
    /// <summary>-1 berarti paletnya ikut diacak.</summary>
    public int WallpaperPalette { get; set; }
    public int WallpaperSeed { get; set; } = 1;
    public int WallpaperGrain { get; set; } = 20;
    public WallpaperRotation WallpaperRotation { get; set; } = WallpaperRotation.Off;
    public bool WallpaperAllScreens { get; set; } = true;
    /// <summary>Berkas gambar atau folder foto.</summary>
    public string WallpaperImage { get; set; } = "";
    public int WallpaperTile { get; set; } = 240;
    /// <summary>Foto tampil utuh di atas salinannya yang buram, bukan dipotong agar memenuhi layar.</summary>
    public bool WallpaperWhole { get; set; }

    /// <summary>0 berarti mati.</summary>
    public int StandbyMinutes { get; set; }
    public bool StandbyWeather { get; set; } = true;
    public bool StandbyPrayer { get; set; } = true;
    public bool StandbyMusic { get; set; } = true;

    /// <summary>Kecepatan prompter dalam kata per menit.</summary>
    public int PrompterSpeed { get; set; } = 130;
    public int PrompterFont { get; set; } = 28;
    public bool PrompterCountdown { get; set; } = true;
    /// <summary>Judul dan petunjuk saat naskah kosong; kosong berarti bawaan.</summary>
    public string PrompterTitle { get; set; } = "";
    public string PrompterHint { get; set; } = "";

    public bool DockOn { get; set; }
    /// <summary>Taskbar Windows disembunyikan selama Dock menyala.</summary>
    public bool DockHideTaskbar { get; set; }
    public DockItem[] DockItems { get; set; } = DockItem.Defaults;
    /// <summary>Isi awalnya sudah diambil dari aplikasi yang tersemat di taskbar.</summary>
    public bool DockSeeded { get; set; }
    public bool DockAllScreens { get; set; } = true;
    public DockLayout DockLayout { get; set; } = DockLayout.Modern;
    public DockPlace DockPlace { get; set; } = DockPlace.Center;
    public DockSpace DockSpace { get; set; } = DockSpace.Reserve;
    public DockHiding DockHiding { get; set; } = DockHiding.Never;
    /// <summary>Aplikasi yang berjalan tetapi tidak tersemat ikut tampil.</summary>
    public bool DockRunning { get; set; } = true;
    /// <summary>Nama selalu tampil di bawah ikon, bukan hanya saat ditunjuk.</summary>
    public bool DockLabels { get; set; }
    /// <summary>Ikon sistem dan jam di ujung kanan Dock.</summary>
    public DockSystem DockSystem { get; set; } = DockSystem.Wide;
    /// <summary>Ikon tersembunyi milik Windows ikut di antaranya; masih uji coba.</summary>
    public bool DockTray { get; set; } = true;
    /// <summary>Profil peramban tampil di menu klik kanan.</summary>
    public bool DockProfiles { get; set; } = true;
    /// <summary>Jendela mengecil ke ikonnya di Dock saat diminimalkan.</summary>
    public bool DockMinimize { get; set; } = true;
    public PartTheme DockTheme { get; set; } = PartTheme.Same;
    public DockMaterial DockMaterial { get; set; } = DockMaterial.Glass;
    public int DockBlur { get; set; } = 60;
    public int DockOpacity { get; set; } = 55;
    /// <summary>Opasitas seluruh alasnya, termasuk kacanya.</summary>
    public int DockFade { get; set; } = 100;
    public bool DockBorder { get; set; } = true;
    public int DockCorner { get; set; } = 20;
    public int DockSize { get; set; } = 44;
    /// <summary>Ukuran terbesar ikon di bawah mouse, dalam persen; 100 berarti tidak membesar.</summary>
    public int DockMagnify { get; set; } = 140;
    public int DockSpacing { get; set; } = 6;
    public int DockMargin { get; set; } = 8;
    /// <summary>Folder berisi ikon SVG atau PNG bernama aplikasinya.</summary>
    public string DockIconFolder { get; set; } = "";

    public StartLogo StartLogo { get; set; } = StartLogo.Lekuk;
    public string StartImage { get; set; } = "";
    public StartStyle StartStyle { get; set; } = StartStyle.Classic;
    public StartPlace StartPlace { get; set; } = StartPlace.Auto;
    public StartSize StartSize { get; set; } = StartSize.Medium;
    /// <summary>Tombol Windows membuka Menu Mulai Lekuk, bukan milik Windows.</summary>
    public bool StartWindowsKey { get; set; }
    public DockItem[] StartPins { get; set; } = [];
    /// <summary>Isi awalnya sudah diambil dari Menu Mulai Windows.</summary>
    public bool StartSeeded { get; set; }

    public bool BarOn { get; set; }
    public bool BarAllScreens { get; set; } = true;
    public BarItem[] BarLeft { get; set; } = BarRules.DefaultLeft;
    public BarItem[] BarRight { get; set; } = BarRules.DefaultRight;
    public int BarHeight { get; set; } = 32;
    public DockMaterial BarMaterial { get; set; } = DockMaterial.Glass;
    /// <summary>Kosong berarti mengikuti tema notch; "aksen" memakai warna aksen.</summary>
    public string BarColor { get; set; } = "";
    public int BarOpacity { get; set; } = 45;
    /// <summary>Menghilang saat jendela aktif dimaksimalkan, sehingga jendelanya memakai seluruh layar.</summary>
    public bool BarAutoHide { get; set; } = true;
    public bool CompactNotch { get; set; } = true;
    public bool BarHideMaximized { get; set; }
    public bool BarDate { get; set; } = true;
    public bool BarSeconds { get; set; }
    public bool BarBatteryPercent { get; set; } = true;

    public bool StageOn { get; set; }
    public StageSide StageSide { get; set; } = StageSide.Left;
    public int StageCount { get; set; } = 4;
    /// <summary>Jajarannya hanya muncul saat kursor di tepi layar, juga di desktop yang kosong.</summary>
    public bool StageAutoHide { get; set; }
    /// <summary>Jendela lain diperkecil saat berpindah, jadi hanya satu yang tampil.</summary>
    public bool StageSingle { get; set; }

    /// <summary>Menanyakan versi terbaru ke GitHub sekali sehari.</summary>
    public bool UpdateCheck { get; set; } = true;
    /// <summary>Ajakan mengaktifkan putaran kipas sudah pernah ditampilkan.</summary>
    public bool FanInvited { get; set; }

    public bool SpacePreview { get; set; } = true;
    public bool ColorVoice { get; set; }

    public bool QuietMode { get; set; }
    public AlertSound AlertSound { get; set; } = AlertSound.Bell;
    public int AlertVolume { get; set; } = 60;
    public AlertStyle AlertStyle { get; set; } = AlertStyle.Card;
    public AlertDuration AlertDuration { get; set; } = AlertDuration.Normal;

    /// <summary>Null berarti otomatis mengikuti monitor.</summary>
    public int? Fps { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    /// <summary>Pengaturan bawaan, dengan bahasa dan daftar buatan pengguna yang tidak bisa dibuat ulang dengan mudah.</summary>
    public AppSettings Fresh() => new AppSettings
    {
        Language = Language, Clock = Clock, Place = Place, PlaceAuto = PlaceAuto, WeatherPlace = WeatherPlace, Calendars = Calendars, CustomTimes = CustomTimes, Worship = Worship,
        ChatProvider = ChatProvider, ChatModels = ChatModels, BackupOn = BackupOn, BackupFolder = BackupFolder, WallpaperOn = WallpaperOn, WallpaperKind = WallpaperKind, WallpaperImage = WallpaperImage,
    }.Normalize();

    public AppSettings Normalize()
    {
        TopMargin = Math.Clamp(TopMargin, 0, 24);
        ClosedHeight = Math.Clamp(ClosedHeight, 28, 44);
        OpacityPercent = Math.Clamp(OpacityPercent, 40, 100);
        GlassBlur = Math.Clamp(GlassBlur, 0, 100);
        GlassTint = Math.Clamp(GlassTint, 20, 100);
        if (!ScaleChoices.Contains(ScalePercent)) ScalePercent = 0;
        if (!IsHexColor(SurfaceColor)) SurfaceColor = "#16213A";
        if (!IsHexColor(SurfaceColor2)) SurfaceColor2 = "#3A1C5C";
        SurfaceGrain = Math.Clamp(SurfaceGrain, 0, 100);
        NotchMonitor ??= "";
        NotchOffset = Math.Clamp(NotchOffset, -4000, 4000);
        if (!NotchRules.GlanceChoices.Contains(PeekMinutes)) PeekMinutes = 0;
        if (!NotchRules.GlanceChoices.Contains(GlanceMinutes)) GlanceMinutes = 0;
        if (HideOnFullscreen is false) Fullscreen = FullscreenMode.Keep;
        HideOnFullscreen = null;
        if (Fps is int fps && !FpsChoices.Contains(fps)) Fps = null;
        if (!AccentChoices.Contains(Accent)) Accent = AccentChoices[0];
        Shortcuts = [.. (Shortcuts ?? []).Where(x => x is { Name.Length: > 0, Target.Length: > 0 }).Take(24)];
        PomodoroFocus = Math.Clamp(PomodoroFocus, 5, 120);
        PomodoroShort = Math.Clamp(PomodoroShort, 1, 60);
        PomodoroLong = Math.Clamp(PomodoroLong, 5, 90);
        PomodoroLongEvery = Math.Clamp(PomodoroLongEvery, 2, 8);
        ClipboardLimit = Math.Clamp(ClipboardLimit, 5, 200);
        BackupFolder = (BackupFolder ?? "").Trim();
        if (!Path.IsPathFullyQualified(BackupFolder)) BackupFolder = "";
        AlertVolume = Math.Clamp(AlertVolume, 0, 100);
        TaskMorningHour = Math.Clamp(TaskMorningHour, 4, 20);
        if (Calendars is null || Calendars.Length > 8 || Calendars.Any(c => c is not { Id.Length: > 0, Name.Length: > 0 }))
            Calendars = [.. (Calendars ?? []).Where(c => c is { Id.Length: > 0, Name.Length: > 0 }).Take(8)];
        EventAlertMinutes = Math.Clamp(EventAlertMinutes, 0, 60);
        WaterGoal = Math.Clamp(WaterGoal, 500, 6000);
        WaterGlass = Math.Clamp(WaterGlass, 50, 1000);
        WaterInterval = Math.Clamp(WaterInterval, 15, 240);
        WaterFrom = Math.Clamp(WaterFrom, 0, 22);
        WaterTo = Math.Clamp(WaterTo, WaterFrom + 1, 24);
        PrayerCorrections = [.. (PrayerCorrections ?? []).Concat(new int[7]).Take(7).Select(m => Math.Clamp(m, -30, 30))];
        HijriCorrection = Math.Clamp(HijriCorrection, -2, 2);
        CustomTimes = [.. (CustomTimes ?? []).Where(t => t is { Name.Length: > 0 }).Take(12)];
        PrayerEarlyMinutes = Math.Clamp(PrayerEarlyMinutes, 0, 60);
        PrayerVolume = Math.Clamp(PrayerVolume, 0, 100);
        PrayerTakbirSeconds = Math.Clamp(PrayerTakbirSeconds, 5, 60);
        ControlOpacity = Math.Clamp(ControlOpacity, 20, 100);
        Currency = (Currency ?? "").Trim() is { Length: > 0 and <= 5 } currency ? currency : "Rp";
        LyricsOffsetMs = Math.Clamp(LyricsOffsetMs, -5000, 5000);
        LyricsBackOpacity = Math.Clamp(LyricsBackOpacity, 20, 100);
        LyricsLines = LyricsLines is 1 or 3 or 5 or 7 ? LyricsLines : 5;
        LyricsSize = Math.Clamp(LyricsSize, 18, 44);
        LyricsWidth = Math.Clamp(LyricsWidth, 420, 1100);
        TodayWidgets = (TodayWidgets ?? []).Where(WidgetGrid.ForNotch.Contains).Distinct().Take(2).ToArray() is { Length: 2 } two ? two : [WidgetKind.Weather, WidgetKind.Prayer];
        CurrencyHome = Search.Currency.Code(CurrencyHome ?? "") ?? "";
        if (!Translation.Languages.Contains(TranslateTo)) TranslateTo = "";
        MusicWebUrl = IsWebUrl(MusicWebUrl) ? MusicWebUrl.Trim() : "";

        Hotkeys = Hotkey.Normalize(Hotkeys);
        MutedApps = [.. (MutedApps ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct().Take(100)];
        CaptureFolder = (CaptureFolder ?? "").Trim();
        ChatModels = [.. (ChatModels ?? []).Where(m => m is { Id.Length: > 0, Name.Length: > 0 }).DistinctBy(m => m.Provider)];
        ChatInstructions = (ChatInstructions ?? "").Trim() is { Length: <= 2000 } instructions ? instructions : ChatInstructions![..2000];
        WidgetOpacity = Math.Clamp(WidgetOpacity, 0, 100);
        WidgetMargin = Math.Clamp(WidgetMargin, 0, 80);
        Widgets = [.. (Widgets ?? []).Where(w => w is { Id.Length: > 0 } && double.IsFinite(w.X) && double.IsFinite(w.Y)).DistinctBy(w => w.Id).Take(MaxWidgets).Select(Clean)];
        WallpaperPalette = Math.Clamp(WallpaperPalette, -1, Desk.WallpaperPalette.All.Length - 1);
        WallpaperGrain = Math.Clamp(WallpaperGrain, 0, 100);
        WallpaperTile = Math.Clamp(WallpaperTile, 80, 800);
        WallpaperImage = (WallpaperImage ?? "").Trim();
        if (!StandbyRule.Minutes.Contains(StandbyMinutes)) StandbyMinutes = 0;
        PrompterSpeed = Math.Clamp(PrompterSpeed, 40, 300);
        PrompterFont = Math.Clamp(PrompterFont, 18, 48);
        PrompterTitle = Short(PrompterTitle, 60);
        PrompterHint = Short(PrompterHint, 160);
        DockItems = DockItem.Clean(DockItems);
        DockBlur = Math.Clamp(DockBlur, 0, 100);
        DockOpacity = Math.Clamp(DockOpacity, 0, 100);
        DockFade = Math.Clamp(DockFade, 20, 100);
        DockCorner = Math.Clamp(DockCorner, 0, 40);
        DockSize = Math.Clamp(DockSize, 28, 80);
        DockMagnify = Math.Clamp(DockMagnify, 100, 200);
        DockSpacing = Math.Clamp(DockSpacing, 0, 24);
        DockMargin = Math.Clamp(DockMargin, 0, 40);
        DockIconFolder = (DockIconFolder ?? "").Trim();
        StartImage = (StartImage ?? "").Trim();
        StartPins = [.. DockItem.Clean(StartPins).Where(i => i.Kind == DockKind.App)];
        (BarLeft, BarRight) = BarRules.Clean(BarLeft, BarRight);
        BarHeight = Math.Clamp(BarHeight, 24, 44);
        BarOpacity = Math.Clamp(BarOpacity, 0, 100);
        if (BarColor is null || BarColor != "aksen" && !IsHexColor(BarColor)) BarColor = "";
        StageCount = Math.Clamp(StageCount, 2, 6);
        var modules = Enum.GetValues<ControlModule>();
        ControlModules = [.. (ControlModules ?? []).Concat(modules.Except(KnownModules ?? [])).Distinct()];
        KnownModules = modules;

        var all = Enum.GetValues<NotchPage>();
        // Halaman baru ditaruh di sebelah halaman yang mendahuluinya di urutan bawaan, bukan di ujung.
        var pages = (Pages ?? []).Distinct().ToList();
        foreach (var page in all.Except(KnownPages ?? []).Except(pages).ToList())
            pages.Insert(1 + all.Where(p => p < page).Select(p => pages.IndexOf(p)).LastOrDefault(i => i >= 0, pages.Count - 1), page);
        Pages = [.. pages];
        if (Pages.Length == 0) Pages = [NotchPage.Home];
        KnownPages = all;
        if (!Pages.Contains(LastPage)) LastPage = Pages[0];
        return this;
    }

    private static string Short(string? text, int length) => (text ?? "").Trim() is var t && t.Length <= length ? t : t[..length];

    private static Widget Clean(Widget w)
    {
        bool size = WidgetGrid.Sizes(w.Kind).Contains(w.Size), color = CardColors.Contains(w.Color);
        if (size && color && w is { Monitor: not null, Folder: not null, Cities: not null, Items: not null }) return w;
        return w with
        {
            Size = size ? w.Size : WidgetGrid.Sizes(w.Kind)[0], Color = color ? w.Color : "",
            Monitor = w.Monitor ?? "", Folder = w.Folder ?? "", Cities = w.Cities ?? [], Items = w.Items ?? [],
        };
    }

    public static bool IsWebUrl(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme is "http" or "https");
}
