using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.App.Pages;
using Lekuk.Core;

namespace Lekuk.App;

public partial class SettingsWindow : Window
{
    private readonly AppServices _app;
    private readonly SettingsService _settings;
    private readonly (string Title, Action Build)[] _sections;

    public static readonly string[] SectionTitles =
    [
        "Tampilan", "Bilah tertutup", "Halaman", "Beranda", "Interaksi", "Dock", "Bar atas", "Menu Mulai", "Stage Manager", "Widget", "Wallpaper", "Layar siaga", "Pusat Kontrol", "Indikator", "Pintasan", "Tangkapan dan pencarian", "Notifikasi", "Peringatan",
        "Waktu", "Harian", "Kalender", "Ibadah", "Lokasi dan cuaca", "Rak dan clipboard", "Musik dan lirik", "Alat", "Tanya AI", "AI coding",
    ];

    public SettingsWindow(AppServices app)
    {
        _app = app;
        _settings = app.Settings;
        ThemeMode = ThemeMode.System;
        InitializeComponent();

        Action[] build =
        [
            BuildLook, BuildBar, BuildPages, BuildHome, BuildInteraction, BuildDock, BuildTopBar, BuildStart, BuildStage, BuildWidgets, BuildWallpaper, BuildStandby, BuildControl, BuildHud, BuildHotkeys, BuildCapture, BuildNotifications, BuildAlerts,
            BuildTime, BuildDaily, BuildCalendar, BuildWorship, BuildPlace, BuildShelf, BuildMusic, BuildTools, BuildChat, BuildAi,
        ];
        _sections = [.. SectionTitles.Zip(build)];
        foreach (var (title, _) in _sections) Sections.Items.Add(T(title));
        Sections.SelectionChanged += (_, _) => { Build(); Scroll.ScrollToTop(); };
        Sections.SelectedIndex = 0;

        ShowStatus();
        _settings.Saved += ShowStatus;
        _app.Ai.ConnectionChanged += Build;
        Closed += (_, _) => { _app.Ai.ConnectionChanged -= Build; _settings.Saved -= ShowStatus; _settings.Flush(); };
        ResetButton.Click += (_, _) =>
        {
            if (MessageBox.Show(this, T("Kembalikan semua pengaturan Lekuk ke bawaan?"), "Lekuk",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _settings.Reset();
            Build();
        };
    }

    public void Select(int index) => Sections.SelectedIndex = index;
    public void Select(string title) => Sections.SelectedIndex = Array.IndexOf(SectionTitles, title);
    public int SectionCount => _sections.Length;

    private DateTime _saidUntil;

    private void ShowStatus()
    {
        if (_settings.SaveFailed) Status.Text = T("Pengaturan berlaku, tetapi gagal disimpan. Periksa ruang disk atau izin folder.");
        else if (DateTime.Now >= _saidUntil) Status.Text = T("Perubahan langsung berlaku dan tersimpan otomatis.");
    }

    /// <summary>Kabar singkat di kaki jendela.</summary>
    private async void Say(string text)
    {
        var until = _saidUntil = DateTime.Now.AddSeconds(4);
        Status.Text = text;
        await Task.Delay(4000);
        if (until == _saidUntil) ShowStatus();
    }

    private void Build()
    {
        Rows.Children.Clear();
        if (Sections.SelectedIndex >= 0) _sections[Sections.SelectedIndex].Build();
    }

    private void BuildLook()
    {
        var s = _settings.Current;
        Header("Tampilan");
        Choice("Tema", [("Ikuti Windows", NotchTheme.Windows), ("Gelap", NotchTheme.Dark), ("Terang", NotchTheme.Light)],
            s.Theme, (x, v) => x.Theme = v);
        Choice("Warna aksen", [("Hijau", "#34C759"), ("Biru", "#0A84FF"), ("Jingga", "#FF9F0A"), ("Merah muda", "#FF6482"), ("Ungu", "#BF5AF2")],
            s.Accent, (x, v) => x.Accent = v);
        FrameworkElement? margin = null;
        Choice("Gaya", [("Menempel di tepi", NotchStyle.Attached), ("Melayang", NotchStyle.Floating)],
            s.Style, (x, v) => { x.Style = v; margin!.IsEnabled = v == NotchStyle.Floating; });
        margin = Range("Jarak dari tepi atas", 0, 24, 1, " px", s.TopMargin, (x, v) => x.TopMargin = v);
        margin.IsEnabled = s.Style == NotchStyle.Floating;
        Range("Tinggi saat tertutup", 28, 44, 1, " px", s.ClosedHeight, (x, v) => x.ClosedHeight = v);
        Range("Kepekatan latar", 40, 100, 5, "%", s.OpacityPercent, (x, v) => x.OpacityPercent = v);
        Choice("Ukuran", [.. AppSettings.ScaleChoices.Select(v => ($"{v}%", v))], s.ScalePercent, (x, v) => x.ScalePercent = v);
        Choice("FPS animasi", [("Otomatis", (int?)null), .. AppSettings.FpsChoices.Select(v => ($"{v}", (int?)v))], s.Fps, (x, v) => x.Fps = v);
    }

    private void BuildBar()
    {
        var s = _settings.Current;
        (string, IdleSlot)[] slots =
        [
            ("Kosong", IdleSlot.Empty), ("Jam", IdleSlot.Clock), ("Tanggal", IdleSlot.Date),
            ("Baterai", IdleSlot.Battery), ("CPU", IdleSlot.Cpu), ("RAM", IdleSlot.Ram), ("Tugas hari ini", IdleSlot.Tasks), ("Air minum", IdleSlot.Water),
        ];
        Header("Bilah tertutup");
        Choice("Kiri", slots, s.LeftSlot, (x, v) => x.LeftSlot = v);
        Choice("Tengah", slots, s.CenterSlot, (x, v) => x.CenterSlot = v);
        Choice("Kanan", slots, s.RightSlot, (x, v) => x.RightSlot = v);
        Choice("Cincin status", [("Tanpa cincin", StatusRing.None), ("Baterai", StatusRing.Battery), ("Target air", StatusRing.Water), ("Tugas selesai", StatusRing.Tasks)], s.Ring, (x, v) => x.Ring = v);
        Toggle("Tampilkan persentase cincin", s.RingPercent, (x, v) => x.RingPercent = v);
        Header("Kegiatan di tengah");
        Note("Kegiatan yang sedang berlangsung menggantikan slot tengah untuk sementara.");
        Toggle("Status AI coding", s.ShowAiInBar, (x, v) => x.ShowAiInBar = v);
        Toggle("Timer yang berjalan", s.ShowTimerInBar, (x, v) => x.ShowTimerInBar = v);
        Toggle("Lagu yang diputar", s.ShowMusicInBar, (x, v) => x.ShowMusicInBar = v);
    }

    private void BuildPages()
    {
        Header("Halaman");
        Note("Halaman teratas menjadi halaman pertama saat notch dibuka.");
        VisibleList(_settings.Current.Pages, id => PageCatalog.Get(id).Title, (s, v) => s.Pages = v, 1);
    }

    private void BuildHome()
    {
        var s = _settings.Current;
        Header("Beranda");
        Choice("Lebar", [("Biasa", false), ("Melebar", true)], s.HomeWide, (x, v) => x.HomeWide = v);
        Note("Mode melebar menambahkan teks yang terakhir disalin dan baris pintasan di bawah jam.");
        Header("Pintasan");
        ItemList(s.Shortcuts, x => T(x.Name), (x, v) => x.Shortcuts = v);
        Action("Aplikasi, berkas, folder, atau alamat web", "Tambah pintasan", () =>
        {
            if (AppPicker.Pick(_app, this) is not { } item) return;
            _settings.Update(x => x.Shortcuts = [.. x.Shortcuts, item]);
            Build();
        });
    }

    /// <summary>Daftar yang bisa diurutkan dan dikurangi.</summary>
    private void ItemList<TItem>(TItem[] items, Func<TItem, string> name, Action<AppSettings, TItem[]> set)
    {
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(Move("\uE70E", "Naikkan", index > 0, () => Swap(index - 1)));
            panel.Children.Add(Move("\uE70D", "Turunkan", index < items.Length - 1, () => Swap(index)));
            panel.Children.Add(Move("\uE74D", "Hapus", true, () => Commit([.. items.Where((_, n) => n != index)])));
            Row(name(items[index]), panel, panel);
        }

        void Swap(int first)
        {
            var next = items.ToArray();
            (next[first], next[first + 1]) = (next[first + 1], next[first]);
            Commit(next);
        }
        void Commit(TItem[] next) { _settings.Update(s => set(s, next)); Build(); }
    }

    private static Button Move(string icon, string name, bool enabled, Action click)
    {
        var glyph = new TextBlock { Text = icon, FontFamily = (System.Windows.Media.FontFamily)Application.Current.Resources["Icons"], FontSize = 12 };
        var button = new Button { Content = glyph, IsEnabled = enabled, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(4, 0, 0, 0), ToolTip = T(name) };
        AutomationProperties.SetName(button, T(name));
        button.Click += (_, _) => click();
        return button;
    }

    private void BuildInteraction()
    {
        var s = _settings.Current;
        Header("Interaksi");
        Choice("Buka dengan", [("Arahkan mouse", NotchTrigger.Hover), ("Klik", NotchTrigger.Click)], s.Trigger, (x, v) => x.Trigger = v);
        Toggle("Ingat halaman terakhir", s.RememberLastPage, (x, v) => x.RememberLastPage = v);
        Toggle("Sembunyikan saat aplikasi layar penuh", s.HideOnFullscreen, (x, v) => x.HideOnFullscreen = v);
    }

    private void BuildAlerts()
    {
        var s = _settings.Current;
        Header("Peringatan");
        Toggle("Mode tenang", s.QuietMode, (x, v) => x.QuietMode = v);
        Note("Suara dan pesan dimatikan. Timer dan pengingat tetap berjalan dan tercatat di aktivitas hari ini.");
        Choice("Bentuk pesan", [("Kartu", AlertStyle.Card), ("Satu baris", AlertStyle.Line)], s.AlertStyle, (x, v) => x.AlertStyle = v);
        Choice("Lama tampil", [("Singkat", AlertDuration.Short), ("Normal", AlertDuration.Normal), ("Lama", AlertDuration.Long)], s.AlertDuration, (x, v) => x.AlertDuration = v);
        Choice("Nada", [("Lonceng", AlertSound.Bell), ("Lembut", AlertSound.Soft), ("Naik", AlertSound.Rise), ("Tanpa suara", AlertSound.None)], s.AlertSound,
            (x, v) => { x.AlertSound = v; _app.Alerts.Play(v); });
        Range("Volume nada", 0, 100, 5, "%", s.AlertVolume, (x, v) => x.AlertVolume = v);
        Action("Contoh pesan", "Coba", () => _app.Alerts.Show(new(T("Contoh pesan"), T("Begini tampilan peringatan dari Lekuk."))));
    }

    private void BuildTime()
    {
        var s = _settings.Current;
        Header("Pomodoro");
        Choice("Tampilan", [("Angka besar", PomodoroStyle.Blocks), ("Roda", PomodoroStyle.Wheel)], s.PomodoroStyle, (x, v) => x.PomodoroStyle = v);
        Range("Lama fokus", 5, 120, 5, T(" mnt"), s.PomodoroFocus, (x, v) => x.PomodoroFocus = v, 62);
        Range("Jeda pendek", 1, 60, 1, T(" mnt"), s.PomodoroShort, (x, v) => x.PomodoroShort = v, 62);
        Range("Jeda panjang", 5, 90, 5, T(" mnt"), s.PomodoroLong, (x, v) => x.PomodoroLong = v, 62);
        Range("Jeda panjang setelah", 2, 8, 1, T(" sesi"), s.PomodoroLongEvery, (x, v) => x.PomodoroLongEvery = v, 62);
        Toggle("Lanjut ke sesi berikutnya otomatis", s.PomodoroAutoNext, (x, v) => x.PomodoroAutoNext = v);
    }

    private void BuildShelf()
    {
        var s = _settings.Current;
        Header("Rak dan clipboard");
        Choice("Tampilan", [("Bento", ShelfStyle.Bento), ("Klasik", ShelfStyle.Classic)], s.ShelfStyle, (x, v) => x.ShelfStyle = v);
        Toggle("Mulai dengan rak kosong", s.ShelfStartEmpty, (x, v) => x.ShelfStartEmpty = v);
        Header("Riwayat teks");
        Toggle("Catat teks yang disalin", s.ClipboardEnabled, (x, v) => x.ClipboardEnabled = v);
        Note("Riwayat hanya ada di memori dan hilang saat Lekuk ditutup. Isi yang ditandai rahasia oleh pengelola kata sandi tidak dicatat.");
        Range("Jumlah yang diingat", 5, 200, 5, "", s.ClipboardLimit, (x, v) => x.ClipboardLimit = v);
        Toggle("Klik langsung menempel", s.ClipboardPasteOnClick, (x, v) => x.ClipboardPasteOnClick = v);
    }

    private void BuildMusic()
    {
        var s = _settings.Current;
        Header("Musik dan lirik");
        Choice("Gaya halaman musik", [("Sampul lagu", MusicStyle.Cover), ("Kaset retro", MusicStyle.Cassette)], s.MusicStyle, (x, v) => x.MusicStyle = v);
        Entry("Alamat pemutar web", "https://", s.MusicWebUrl, (x, v) => x.MusicWebUrl = v, v => v.Length == 0 || AppSettings.IsWebUrl(v));
        Note("Misalnya alamat Navidrome, Jellyfin, atau YouTube Music. Muncul sebagai tombol saat tidak ada lagu.");
        Header("Lirik");
        Toggle("Cari lirik di internet", s.LyricsOnline, (x, v) => x.LyricsOnline = v);
        Note("Judul, artis, album, dan durasi lagu dikirim ke lrclib.net, hanya untuk yang tampak seperti lagu. Lirik yang ditemukan disimpan di komputer ini.");
        Range("Koreksi waktu lirik", -5000, 5000, 100, " ms", s.LyricsOffsetMs, (x, v) => x.LyricsOffsetMs = v, 74);
        Toggle("Tampilkan lirik melayang", s.FloatingLyrics, (x, v) => x.FloatingLyrics = v);
        Toggle("Kunci lirik melayang (klik tembus)", s.FloatingLyricsLocked, (x, v) => x.FloatingLyricsLocked = v);
    }

    private void BuildAi()
    {
        var s = _settings.Current;
        Header("AI coding");
        var connect = new Button { Content = _app.Ai.Connection == AiConnection.NotConnected ? T("Hubungkan") : T("Lepas") };
        connect.Click += (_, _) => AiConnectDialog.Toggle(_app.Ai, this);
        Row(_app.Ai.Connection switch
        {
            AiConnection.NotConnected => T("Claude Code: belum terhubung"),
            AiConnection.PortBusy => T("Claude Code: port {0} dipakai aplikasi lain", ClaudeHooks.Port),
            _ => T("Claude Code: terhubung"),
        }, connect, connect);
        Toggle("Buka sebentar saat butuh izin atau jawaban", s.PeekWhenAttention, (x, v) => x.PeekWhenAttention = v);
        Toggle("Buka sebentar saat selesai atau gagal", s.PeekWhenDone, (x, v) => x.PeekWhenDone = v);
    }

    private void Header(string text) => Rows.Children.Add(new TextBlock
    {
        Text = T(text), FontSize = 20, FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, Rows.Children.Count == 0 ? 2 : 26, 0, 8),
    });

    private void Note(string text) => Rows.Children.Add(new TextBlock
    {
        Text = T(text), FontSize = 12.5, Opacity = 0.72, TextWrapping = TextWrapping.Wrap, MaxWidth = 520,
        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -2, 0, 8),
    });

    private void Choice<TValue>(string label, (string Text, TValue Value)[] options, TValue current, Action<AppSettings, TValue> set)
    {
        var box = new ComboBox { Width = 210 };
        foreach (var option in options) box.Items.Add(T(option.Text));
        box.SelectedIndex = Array.FindIndex(options, o => EqualityComparer<TValue>.Default.Equals(o.Value, current));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) _settings.Update(s => set(s, options[box.SelectedIndex].Value));
        };
        Row(label, box, box);
    }

    private FrameworkElement Range(string label, int min, int max, int step, string unit, int current, Action<AppSettings, int> set, double valueWidth = 50)
    {
        var value = new TextBlock { Text = current + unit, Width = valueWidth, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = current, Width = 160,
            TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += (_, e) =>
        {
            int v = (int)Math.Round(e.NewValue);
            value.Text = v + unit;
            _settings.Update(s => set(s, v));
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(slider);
        panel.Children.Add(value);
        return Row(label, panel, slider);
    }

    private void Action(string label, string button, Action click)
    {
        var element = new Button { Content = T(button) };
        element.Click += (_, _) => click();
        Row(label, element, element);
    }

    private void Toggle(string label, bool current, Action<AppSettings, bool> set)
    {
        var box = new CheckBox { IsChecked = current, MinWidth = 0 };
        // Bukan Click: pembaca layar mengubah centang tanpa mengeklik.
        box.Checked += (_, _) => _settings.Update(s => set(s, true));
        box.Unchecked += (_, _) => _settings.Update(s => set(s, false));
        Row(label, box, box);
    }

    // Disimpan saat selesai mengetik; isi yang tidak sah dikembalikan ke nilai sebelumnya.
    private void Entry(string label, string hint, string current, Action<AppSettings, string> set, Func<string, bool> valid)
    {
        var box = new TextBox { Text = current, Width = 260, VerticalAlignment = VerticalAlignment.Center };
        var ghost = new TextBlock { Text = hint, Opacity = 0.55, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        Hint();
        box.TextChanged += (_, _) => Hint();
        box.LostKeyboardFocus += (_, _) =>
        {
            string text = box.Text.Trim();
            if (valid(text)) { current = text; _settings.Update(s => set(s, text)); }
            else box.Text = current;
        };
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(ghost);
        Row(label, field, box);

        void Hint() => ghost.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement Row(string label, UIElement editor, DependencyObject named)
    {
        label = T(label);
        AutomationProperties.SetName(named, label);
        var row = new DockPanel { MinHeight = 44 };
        DockPanel.SetDock(editor, Dock.Right);
        row.Children.Add(editor);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 16, 0) });
        Rows.Children.Add(row);
        return row;
    }
}
