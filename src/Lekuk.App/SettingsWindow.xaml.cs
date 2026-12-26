using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.App.Widgets;
using Lekuk.Core;
using Lekuk.Core.Widgets;
using Lekuk.Windows;

namespace Lekuk.App;

public partial class SettingsWindow : Window
{
    private readonly AppServices _app;
    private readonly SettingsService _settings;
    private readonly (string Title, Action Build)[] _sections;

    public static readonly string[] SectionTitles =
    [
        "Umum",
        "Tampilan", "Bilah tertutup", "Halaman", "Beranda", "Interaksi",
        "Dock", "Bar atas", "Menu Mulai", "Stage Manager", "Widget", "Wallpaper", "Layar siaga",
        "Pusat Kontrol", "Indikator", "Pintasan keyboard", "Tangkapan dan pencarian", "Notifikasi", "Peringatan",
        "Waktu", "Harian", "Kalender", "Ibadah", "Lokasi dan cuaca",
        "Rak dan clipboard", "Musik dan lirik", "Alat", "Tanya AI", "AI coding", "Tentang",
    ];

    /// <summary>Judul kelompok di daftar kiri dan banyaknya bagian di bawahnya.</summary>
    private static readonly (string? Title, int Count)[] Groups = [(null, 1), ("Notch", 5), ("Desktop", 7), ("Sistem", 6), ("Sehari-hari", 5), ("Lainnya", 6)];

    /// <param name="Row">Baris yang dituju; null berarti awal bagiannya.</param>
    private sealed record Target(int Section, string? Row = null);

    private List<Target>? _index;
    private StackPanel? _into; // panel sementara saat semua bagian dibaca untuk pencarian
    private int _section;
    private AppSettings? _undo;

    private StackPanel Rows => _into ?? _group ?? RowsPanel;
    private bool _recording;
    private readonly List<Action> _refreshValues = [];

    public SettingsWindow(AppServices app)
    {
        _app = app;
        _settings = app.Settings;
        InitializeComponent();
        ApplyPalette();
        Activated += (_, _) => ApplyTitleBar();
        Deactivated += (_, _) => ApplyTitleBar();
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Height = Math.Clamp(SystemParameters.WorkArea.Height - 24, MinHeight, Height);
        Width = Math.Clamp(SystemParameters.WorkArea.Width - 24, MinWidth, Width);
        SizeChanged += (_, _) =>
        {
            Rail.Width = new GridLength(ActualWidth < 840 ? 213 : 252);
            Shortcut.Show(Find.Text.Length == 0 && ActualWidth >= 840);
        };
        this.Reads();

        Action[] build =
        [
            BuildGeneral,
            BuildLook, BuildBar, BuildPages, BuildHome, BuildInteraction,
            BuildDock, BuildTopBar, BuildStart, BuildStage, BuildWidgets, BuildWallpaper, BuildStandby,
            BuildControl, BuildHud, BuildHotkeys, BuildCapture, BuildNotifications, BuildAlerts,
            BuildTime, BuildDaily, BuildCalendar, BuildWorship, BuildPlace,
            BuildShelf, BuildMusic, BuildTools, BuildChat, BuildAi, BuildAbout,
        ];
        _sections = [.. SectionTitles.Zip(build)];
        Sections.SelectionChanged += (_, _) => { if (Sections.SelectedItem is ListBoxItem { Tag: Target target }) Open(target); };
        ListSections();
        ClearFind.Click += (_, _) => { Find.Clear(); Find.Focus(); };
        Find.TextChanged += (_, _) => Search();
        Find.PreviewKeyDown += OnFindKey;
        // Dibaca begitu kolomnya dipilih, supaya huruf pertama tidak tersendat.
        Find.GotKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => _index ??= ReadRows(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        PreviewKeyDown += (_, e) => { if (!_recording && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Find.Focus(); Find.SelectAll(); e.Handled = true; } };

        ShowStatus();
        _settings.Saved += ShowStatus;
        _settings.Changed += OnChanged;
        _app.ThemeChanged += ApplyPalette;
        _app.Ai.ConnectionChanged += ConnectionChanged;
        Closed += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            _app.Ai.ConnectionChanged -= ConnectionChanged;
            _app.ThemeChanged -= ApplyPalette;
            _settings.Saved -= ShowStatus;
            _settings.Changed -= OnChanged;
            _settings.Flush();
        };
        UndoButton.Click += (_, _) =>
        {
            if (_undo is { } before) _settings.Replace(before);
            Build();
            Say(T("Pengaturan sebelumnya kembali."));
        };
        ResetButton.Click += (_, _) =>
        {
            var before = _settings.Current.Clone();
            _settings.Replace(before.Fresh());
            Build();
            Offer(T("Semua pengaturan kembali ke bawaan. Kalender, lokasi, dan catatan tidak dihapus."), before);
        };
    }

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) Dispatcher.BeginInvoke(ApplyPalette);
    }

    private void ConnectionChanged()
    {
        _index = null;
        if (_sections[_section].Build == BuildAi) Build();
    }

    private void ListSections()
    {
        Sections.Items.Clear();
        int next = 0;
        foreach (var (title, count) in Groups)
        {
            if (title is not null) Sections.Items.Add(Caption(T(title)));
            for (int i = 0; i < count; i++, next++) Sections.Items.Add(MenuItem(new Target(next)));
        }
        var current = Sections.Items.OfType<ListBoxItem>().First(i => i.Tag is Target t && t.Section == _section);
        Sections.SelectedItem = current;
        Sections.ScrollIntoView(current);
    }

    private static ListBoxItem Caption(string text) => new()
    {
        Content = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = 0.75, TextWrapping = TextWrapping.Wrap }, IsEnabled = false, Focusable = false, Padding = new Thickness(10, 14, 10, 4),
    };

    private void Search()
    {
        FindHint.Show(Find.Text.Length == 0);
        ClearFind.Show(Find.Text.Length != 0);
        Shortcut.Show(Find.Text.Length == 0 && ActualWidth >= 840);
        string[] words = Find.Text.ToLower(Culture).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) { ListSections(); return; }
        _index ??= ReadRows();
        Sections.Items.Clear();
        foreach (var target in _index.Where(t => words.All($"{t.Row} {T(SectionTitles[t.Section])}".ToLower(Culture).Contains)).OrderBy(t => t.Row is null ? 0 : 1).Take(40))
            Sections.Items.Add(MenuItem(target));
        if (Sections.Items.Count > 0) Sections.ScrollIntoView(Sections.Items[0]);
        if (Sections.Items.Count == 0) Sections.Items.Add(Caption(T("Tidak ada yang cocok.")));
    }

    private void OnFindKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Find.Text.Length > 0) Find.Clear();
        else if (e.Key is Key.Down or Key.Enter && Sections.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is Target) is { } first)
        {
            first.IsSelected = true;
            if (e.Key == Key.Down) first.Focus();
        }
        else return;
        e.Handled = true;
    }

    // Semua bagian dibangun sekali di luar layar supaya labelnya bisa dicari tanpa daftar terpisah yang bisa ketinggalan.
    private List<Target> ReadRows()
    {
        var found = new List<Target>();
        _into = new StackPanel();
        try
        {
            for (int i = 0; i < _sections.Length; i++)
            {
                _into.Children.Clear();
                _sections[i].Build();
                found.Add(new(i));
                string title = T(SectionTitles[i]);
                found.AddRange(_into.Children.OfType<FrameworkElement>().Select(r => r.Tag as string).Where(t => t is not null && t != title).Distinct().Select(t => new Target(i, t)));
            }
        }
        finally { _into = null; }
        return found;
    }

    private void Open(Target target)
    {
        int direction = Math.Sign(target.Section - _section);
        _section = target.Section;
        Build();
        Scroll.ScrollToTop();
        if (IsLoaded && direction != 0 && Motion.IsOn)
        {
            var shift = new TranslateTransform();
            RowsPanel.RenderTransform = shift;
            shift.Play(TranslateTransform.YProperty, 0, 245, Motion.Spring, from: direction * 10);
        }
        if (target.Row is null) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (Sections.SelectedItem is not ListBoxItem { Tag: Target selected } || target != selected) return;
            if (_shown.FirstOrDefault(r => r.Tag as string == target.Row && r.IsVisible) is not { } row) return;
            Scroll.ScrollToVerticalOffset(Math.Max(0, row.TranslatePoint(default, RowsPanel).Y - 32));
            var mark = Theme.Accent.Clone();
            mark.Opacity = 0.25;
            if (row is Border border) border.Background = mark;
            else if (row is TextBlock heading) heading.Background = mark;
            mark.Play(Brush.OpacityProperty, new DoubleAnimation(0.25, 0, Motion.Time(1150)) { BeginTime = TimeSpan.FromMilliseconds(550) });
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void Select(int index)
    {
        _section = Math.Clamp(index, 0, _sections.Length - 1);
        if (Find.Text.Length > 0) Find.Clear(); else ListSections();
    }

    public void Select(string title) => Select(Math.Max(0, Array.IndexOf(SectionTitles, title)));
    public int SectionCount => _sections.Length;
    /// <summary>Nama baris yang sedang tampil, untuk pemeriksa tampilan.</summary>
    internal IEnumerable<string> RowLabels => _shown.Select(r => r.Tag as string).OfType<string>();

    /// <summary>Kabar tentang perubahan besar, dengan tombol untuk membatalkannya selama belum ada perubahan lain.</summary>
    private void Offer(string text, AppSettings before)
    {
        _undo = before;
        UndoButton.Visibility = Visibility.Visible;
        _saidUntil = DateTime.MaxValue;
        Status.Text = text;
    }

    private void OnChanged()
    {
        ApplyPalette();
        _index = null;
        foreach (var refresh in _refreshValues) refresh();
        // Daftarnya juga bisa berubah dari tempat lain, misalnya karena ikon di Dock diseret.
        if (_lists.Exists(same => !same())) Dispatcher.BeginInvoke(Build);
        if (_undo is null) return;
        _undo = null;
        UndoButton.Visibility = Visibility.Collapsed;
        _saidUntil = default;
    }

    private DateTime _saidUntil;

    private void ShowStatus()
    {
        StatusIcon.Text = _settings.SaveFailed ? "\uE7BA" : "\uE73E";
        StatusIcon.Tint(_settings.SaveFailed ? "Ink" : "AccentMark");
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
        var focus = _parts.Find(p => p.Control.IsKeyboardFocused);
        _parts.Clear();
        _lists.Clear();
        _shown.Clear();
        _refreshValues.Clear();
        _group = null;
        RowsPanel.Children.Clear();
        SectionTitle.Text = T(_sections[_section].Title);
        _sections[_section].Build();
        if (focus is not null) Dispatcher.BeginInvoke(() => Refocus(focus), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void BuildLook()
    {
        var s = _settings.Current;
        NotchPreview();
        Header("Tampilan");
        Choice("Tema", [("Ikuti Windows", NotchTheme.Windows), ("Gelap", NotchTheme.Dark), ("Terang", NotchTheme.Light), ("Warna sendiri", NotchTheme.Custom)], s.Theme, (x, v) => { x.Theme = v; Dispatcher.BeginInvoke(Build); });
        if (s.Theme == NotchTheme.Custom) ColorRow("Warna latar", s.SurfaceColor, (x, v) => x.SurfaceColor = v);
        Choice("Isian latar", [("Polos", SurfaceFill.Plain), ("Gradasi lembut", SurfaceFill.Soft), ("Gradasi penuh", SurfaceFill.Full)], s.SurfaceFill, (x, v) => { x.SurfaceFill = v; Dispatcher.BeginInvoke(Build); });
        if (s.SurfaceFill == SurfaceFill.Full) ColorRow("Warna kedua", s.SurfaceColor2, (x, v) => x.SurfaceColor2 = v);
        Range("Butiran", 0, 100, 5, "%", s.SurfaceGrain, (x, v) => x.SurfaceGrain = v);
        if (s.Backdrop == NotchBackdrop.Plain) Range("Kepekatan latar", 40, 100, 5, "%", s.OpacityPercent, (x, v) => x.OpacityPercent = v);
        else
        {
            Range("Keburaman kaca", 0, 100, 5, "%", s.GlassBlur, (x, v) => x.GlassBlur = v);
            Range("Kepekatan warna kaca", 20, 100, 5, "%", s.GlassTint, (x, v) => x.GlassTint = v);
            Note("Kacanya memakai wallpaper yang diburamkan. Di wallpaper terang, warnanya dipekatkan seperlunya supaya teks tetap terbaca.");
        }
        AccentRow(s.Accent);

        Header("Bentuk");
        Choice("Gaya", [("Klasik", (NotchStyle.Attached, NotchBackdrop.Plain)), ("Kaca buram", (NotchStyle.Attached, NotchBackdrop.Glass)), ("Melayang", (NotchStyle.Floating, NotchBackdrop.Plain)), ("Melayang, kaca buram", (NotchStyle.Floating, NotchBackdrop.Glass))],
            (s.Style, s.Backdrop), (x, v) => { (x.Style, x.Backdrop) = v; Dispatcher.BeginInvoke(Build); });
        var margin = Range("Jarak dari tepi atas", 0, 24, 1, " px", s.TopMargin, (x, v) => x.TopMargin = v);
        margin.IsEnabled = s.Style == NotchStyle.Floating;
        var main = DisplayInfo.Primary();
        var monitor = _app.NotchMonitor;
        var closed = Range("Tinggi saat tertutup", 28, 44, 1, " px", s.ClosedHeight, (x, v) => x.ClosedHeight = v);
        closed.IsEnabled = !NotchRules.FollowsBar(s) || (monitor.Device != main.Device && !s.BarAllScreens);
        if (!closed.IsEnabled) Note("Selama bar atas menyala, tinggi notch mengikuti tinggi bar itu.");

        Header("Letak dan ukuran");
        List<(string, string)> screens = [("Layar utama", ""), .. DisplayInfo.All().Where(m => m != main).Select((m, i) => (T("Layar {0}, {1}", i + 2, L.Fixed($"{m.Width} × {m.Height}")), m.Device))];
        if (screens.All(x => x.Item2 != s.NotchMonitor)) screens.Add(("Layar yang sedang dilepas", s.NotchMonitor));
        Choice("Layar", [.. screens], s.NotchMonitor, (x, v) => { x.NotchMonitor = v; Dispatcher.BeginInvoke(Build); });
        Toggle("Ringkaskan panel notch", s.CompactNotch, (x, v) => x.CompactNotch = v);
        Choice("Ukuran", [.. AppSettings.ScaleChoices.Select(v => (v == 0 ? "Otomatis" : $"{v}%", v))], s.ScalePercent, (x, v) => { x.ScalePercent = v; Dispatcher.BeginInvoke(Build); });
        Toggle("Kunci posisi", s.NotchLocked, (x, v) => x.NotchLocked = v);
        Note("Bila kuncinya dilepas, notch bisa digeser ke kiri dan kanan dengan menyeret bagian atasnya.");
        double width = monitor.Width / DisplayInfo.ScaleOf(monitor), scale = NotchRules.Scale(s.ScalePercent, width) / 100.0;
        int Offset(int wanted) => (int)Math.Round(NotchRules.Offset(wanted, width, scale));
        int limit = Offset(4000);
        var shift = Range("Geser dari tengah", -limit, limit, 1, v => L.Fixed($"{v} px"), Offset(s.NotchOffset),
            (x, v) => x.NotchOffset = Offset(v), read: x => Offset(x.NotchOffset), keyStep: 12);
        shift.IsEnabled = limit > 0;
        Action("Kembalikan ke tengah layar", "Tengahkan", () => _settings.Update(x => x.NotchOffset = 0));

        Header("Animasi");
        Choice("FPS animasi", [("Otomatis", (int?)null), .. AppSettings.FpsChoices.Select(v => ($"{v}", (int?)v))], s.Fps, (x, v) => x.Fps = v);
        Note("Otomatis mengikuti kecepatan refresh layar, dan turun ke 60 saat penghemat energi Windows menyala.");
        Toggle("Animasi lebih singkat", s.FastAnimation, (x, v) => x.FastAnimation = v);
    }

    private void BuildBar()
    {
        var s = _settings.Current;
        (string, IdleSlot)[] slots =
        [
            ("Kosong", IdleSlot.Empty), ("Jam", IdleSlot.Clock), ("Tanggal", IdleSlot.Date),
            ("Baterai", IdleSlot.Battery), ("CPU", IdleSlot.Cpu), ("RAM", IdleSlot.Ram), ("Suhu", IdleSlot.Temperature), ("GPU", IdleSlot.Gpu), ("Suhu GPU", IdleSlot.GpuTemperature), ("Tugas hari ini", IdleSlot.Tasks), ("Air minum", IdleSlot.Water),
        ];
        NotchPreview();
        Header("Bilah tertutup");
        Choice("Kiri", slots, s.LeftSlot, (x, v) => x.LeftSlot = v);
        Choice("Tengah", slots, s.CenterSlot, (x, v) => x.CenterSlot = v);
        Choice("Kanan", slots, s.RightSlot, (x, v) => x.RightSlot = v);
        var swap = new Button { Content = T("Tukar kiri dan kanan") };
        swap.Click += (_, _) => { _settings.Update(x => (x.LeftSlot, x.RightSlot) = (x.RightSlot, x.LeftSlot)); Build(); };
        var plain = new Button { Content = T("Pulihkan"), Margin = new Thickness(8, 0, 0, 0) };
        plain.Click += (_, _) => { var fresh = new AppSettings(); _settings.Update(x => (x.LeftSlot, x.CenterSlot, x.RightSlot) = (fresh.LeftSlot, fresh.CenterSlot, fresh.RightSlot)); Build(); };
        var both = new WrapPanel { Children = { swap, plain } };
        Row("Susunan slot", both, both);
        AutomationProperties.SetName(plain, T("Pulihkan susunan slot"));
        Choice("Cincin status", [("Tanpa cincin", StatusRing.None), ("Baterai", StatusRing.Battery), ("Target air", StatusRing.Water), ("Tugas selesai", StatusRing.Tasks)], s.Ring, (x, v) => x.Ring = v);
        Toggle("Tampilkan persentase cincin", s.RingPercent, (x, v) => x.RingPercent = v);

        Header("Mata");
        Toggle("Mata yang berkedip saat bagian tengah kosong", s.IdleEyes, (x, v) => x.IdleEyes = v);
        Choice("Gaya mata", [("Bersinar", EyeStyle.Glow), ("Klasik", EyeStyle.Classic)], s.EyeStyle, (x, v) => x.EyeStyle = v);
        Toggle("Melirik ke arah kursor", s.EyesFollow, (x, v) => x.EyesFollow = v);
        Toggle("Terpejam saat kata sandi diketik", s.EyesShy, (x, v) => x.EyesShy = v);
        Note("HanzDeck hanya menanyakan ke Windows apakah kolom yang dipakai kolom sandi. Isinya tidak pernah dibaca.");

        Header("Kegiatan di tengah");
        Note("Kegiatan yang sedang berlangsung tampil di sebelah isi slot tengah.");
        Toggle("Status AI coding", s.ShowAiInBar, (x, v) => x.ShowAiInBar = v);
        Toggle("Timer yang berjalan", s.ShowTimerInBar, (x, v) => x.ShowTimerInBar = v);
        Toggle("Lagu yang diputar", s.ShowMusicInBar, (x, v) => x.ShowMusicInBar = v);
        Toggle("Lirik menggantikan judul lagu", s.LyricsInBar, (x, v) => x.LyricsInBar = v);
        Note("Selama lagu diputar, status AI cukup berupa titik, kecuali bila butuh jawabanmu.");

        Header("Notch minimal");
        Toggle("Hanya tampilkan jam", s.NotchMinimal, (x, v) => x.NotchMinimal = v);
        Toggle("Logo kecil di notch minimal dan tipis", s.ThinLogo, (x, v) => x.ThinLogo = v);

        Header("Mengintip");
        Choice("Terbuka sendiri sebentar", Every(), s.PeekMinutes, (x, v) => x.PeekMinutes = v);
        Note("Notch terbuka beberapa detik di halaman pertama, lalu tertutup lagi. Notch minimal cukup melebar.");
    }

    private static (string, int)[] Every() => [.. NotchRules.GlanceChoices.Select(m => (m == 0 ? "Tidak" : T("Tiap {0} menit", m), m))];

    private void BuildPages()
    {
        Header("Halaman");
        Note("Halaman teratas menjadi halaman pertama saat notch dibuka.");
        VisibleList(s => s.Pages, id => PageCatalog.Get(id).Title, (s, v) => s.Pages = v, 1);
    }

    private void BuildHome()
    {
        var s = _settings.Current;
        Header("Beranda");
        Choice("Lebar halaman", [("Biasa", false), ("Melebar", true)], s.HomeWide, (x, v) => x.HomeWide = v);
        Note("Mode melebar menambahkan teks yang terakhir disalin dan baris pintasan di bawah jam.");
        Header("Hari ini");
        (string, WidgetKind)[] kinds = [.. WidgetGrid.ForNotch.Select(k => (WidgetText.Name(k), k))];
        // Memilih widget yang sudah tampil di sebelahnya menukar letak keduanya.
        Choice("Widget pertama", kinds, s.TodayWidgets[0], (x, v) => { x.TodayWidgets = [v, v == x.TodayWidgets[1] ? x.TodayWidgets[0] : x.TodayWidgets[1]]; Dispatcher.BeginInvoke(Build); });
        Choice("Widget kedua", kinds, s.TodayWidgets[1], (x, v) => { x.TodayWidgets = [v == x.TodayWidgets[0] ? x.TodayWidgets[1] : x.TodayWidgets[0], v]; Dispatcher.BeginInvoke(Build); });
        Note("Tampil di halaman Hari ini, di sebelah acara pekan ini dan notifikasi terbaru.");
        Header("Pintasan");
        ItemList(x => x.Shortcuts, x => T(x.Name), (x, v) => x.Shortcuts = v);
        Action("Aplikasi, berkas, folder, atau alamat web", "Tambah pintasan", () =>
        {
            if (AppPicker.Pick(_app, this) is not { } item) return;
            _settings.Update(x => x.Shortcuts = [.. x.Shortcuts, item]);
            Build();
        });
    }

    /// <summary>Bagian yang bisa ditekan di sebuah baris daftar, supaya fokus keyboard ikut pindah bersama barisnya.</summary>
    private sealed record ListPart(int List, object Item, int Index, int Part, Control Control);
    private readonly List<ListPart> _parts = [];
    private readonly List<Func<bool>> _lists = []; // apakah isinya masih sama dengan yang ditampilkan

    private static bool Same(object a, object b) => a is ValueType ? a.Equals(b) : ReferenceEquals(a, b);

    private void Refocus(ListPart old)
    {
        var row = _parts.FindAll(p => p.List == old.List && Same(p.Item, old.Item));
        // Barisnya sudah dihapus, jadi pindah ke yang menggantikan tempatnya.
        if (row.Count == 0 && _parts.Where(p => p.List == old.List).Select(p => p.Index).DefaultIfEmpty(-1).Max() is var last and >= 0)
            row = _parts.FindAll(p => p.List == old.List && p.Index == Math.Min(old.Index, last));
        (row.Find(p => p.Part == old.Part && p.Control.IsEnabled) ?? row.Find(p => p.Control.IsEnabled))?.Control.Focus();
    }

    private int WatchList<TItem>(Func<AppSettings, TItem[]> get)
    {
        var shown = get(_settings.Current);
        if (_into is null) _lists.Add(() => get(_settings.Current).AsSpan().SequenceEqual(shown));
        return _lists.Count;
    }

    private StackPanel ListButtons(int list, object item, int index, params Control[] controls)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < controls.Length; i++)
        {
            panel.Children.Add(controls[i]);
            if (_into is null) _parts.Add(new(list, item, index, i + 1, controls[i]));
        }
        return panel;
    }

    private RowGrip Grip(int list, object item, int index, string label)
    {
        var grip = new RowGrip { ToolTip = T("Tahan lalu geser untuk mengurutkan. Dengan keyboard, tekan panah atas atau bawah.") };
        AutomationProperties.SetName(grip, T("Urutkan {0}", label));
        if (_into is null) _parts.Add(new(list, item, index, 0, grip));
        return grip;
    }

    private RowSorter Sorter<TItem>(Func<AppSettings, TItem[]> get, Action<AppSettings, TItem[]> set, TItem[] shown) where TItem : notnull =>
        _sorter = new(Rows, Scroll, (from, to) => EditList(get, set, shown[from], (now, at) => Reorder.Move(now, at, at + to - from)));

    /// <summary>Daftar terakhir di bagian ini, untuk pemeriksa tampilan.</summary>
    internal RowSorter? _sorter;

    /// <summary>Mengubah susunan terbaru, bukan yang sedang ditampilkan: Dock misalnya juga bisa diatur dengan menyeret ikonnya.</summary>
    private void EditList<TItem>(Func<AppSettings, TItem[]> get, Action<AppSettings, TItem[]> set, TItem item, Action<List<TItem>, int> change) where TItem : notnull => _settings.Update(s =>
    {
        var now = get(s).ToList();
        int at = now.FindIndex(x => Same(x, item));
        if (at < 0) return;
        change(now, at);
        set(s, [.. now]);
    });

    /// <summary>Daftar yang bisa diurutkan dan dikurangi. Halamannya dibangun ulang sendiri setelah isinya berubah.</summary>
    private void ItemList<TItem>(Func<AppSettings, TItem[]> get, Func<TItem, string> name, Action<AppSettings, TItem[]> set) where TItem : notnull
    {
        var items = get(_settings.Current);
        int list = WatchList(get);
        var sorter = Sorter(get, set, items);
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            string label = T(name(item));
            var grip = Grip(list, item, i, label);
            var panel = ListButtons(list, item, i, Move("\uE74D", "Hapus", true, () => EditList(get, set, item, (now, at) => now.RemoveAt(at))));
            sorter.Add((Border)Row(label, panel, panel, leading: grip), grip);
        }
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
        Choice("Ikon halaman", [("Selalu tampil", false), ("Saat bagian atas ditunjuk", true)], s.NavOnHover, (x, v) => x.NavOnHover = v);
        Action("Susunan ringkas: notch pendek, animasi singkat, ikon tersembunyi", "Pakai", () =>
        {
            var before = _settings.Current.Clone();
            _settings.Update(x => (x.ClosedHeight, x.ScalePercent, x.FastAnimation, x.NavOnHover, x.HomeWide, x.AlertStyle) = (28, 100, true, true, false, AlertStyle.Line));
            Build();
            Offer(T("Susunan {0} dipakai.", T("Ringkas")), before);
        });

        Header("Layar penuh dan layar terbagi");
        Choice("Saat aplikasi memakai layar penuh", [("Sembunyikan notch", FullscreenMode.Hide), ("Notch tipis", FullscreenMode.Thin), ("Tetap tampil", FullscreenMode.Keep)], s.Fullscreen, (x, v) => x.Fullscreen = v);
        Toggle("Berlaku juga untuk video di browser", s.FullscreenBrowsers, (x, v) => x.FullscreenBrowsers = v);
        Toggle("Notch tipis saat dua jendela berbagi layar", s.ThinOnSplit, (x, v) => x.ThinOnSplit = v);
        Choice("Info sekilas di notch tipis", Every(), s.GlanceMinutes, (x, v) => x.GlanceMinutes = v);
        Note("Notch tipis hanya garis kecil di tepi atas. Arahkan mouse ke sana untuk membukanya seperti biasa.");
    }

    private void BuildAlerts()
    {
        var s = _settings.Current;
        Header("Peringatan");
        Toggle("Mode tenang", s.QuietMode, (x, v) => x.QuietMode = v);
        Note("Suara dan peringatan dimatikan. Timer dan pengingat tetap berjalan dan tercatat di aktivitas hari ini.");
        Choice("Bentuk peringatan", [("Kartu", AlertStyle.Card), ("Satu baris", AlertStyle.Line)], s.AlertStyle, (x, v) => x.AlertStyle = v);
        Choice("Lama tampil", [("Singkat", AlertDuration.Short), ("Normal", AlertDuration.Normal), ("Lama", AlertDuration.Long)], s.AlertDuration, (x, v) => x.AlertDuration = v);
        Choice("Nada", [("Lonceng", AlertSound.Bell), ("Lembut", AlertSound.Soft), ("Naik", AlertSound.Rise), ("Tanpa suara", AlertSound.None)], s.AlertSound,
            (x, v) => { x.AlertSound = v; _app.Alerts.Play(v); });
        Range("Volume nada", 0, 100, 5, "%", s.AlertVolume, (x, v) => x.AlertVolume = v);
        Action("Contoh peringatan", "Coba", () => _app.Alerts.Show(new(T("Contoh peringatan"), T("Begini tampilan peringatan dari HanzDeck."))));
    }

    private void BuildTime()
    {
        var s = _settings.Current;
        Header("Pomodoro");
        Choice("Tampilan", [("Blok", PomodoroStyle.Blocks), ("Roda", PomodoroStyle.Wheel)], s.PomodoroStyle, (x, v) => x.PomodoroStyle = v);
        Range("Lama fokus", 5, 120, 5, T(" mnt"), s.PomodoroFocus, (x, v) => x.PomodoroFocus = v, 62);
        Range("Jeda pendek", 1, 60, 1, T(" mnt"), s.PomodoroShort, (x, v) => x.PomodoroShort = v, 62);
        Range("Jeda panjang", 5, 90, 5, T(" mnt"), s.PomodoroLong, (x, v) => x.PomodoroLong = v, 62);
        Range("Jeda panjang setelah", 2, 8, 1, v => T("{0} sesi", v), s.PomodoroLongEvery, (x, v) => x.PomodoroLongEvery = v, 62);
        Toggle("Lanjut ke sesi berikutnya otomatis", s.PomodoroAutoNext, (x, v) => x.PomodoroAutoNext = v);
        Header("Saat waktunya habis");
        Toggle("Bunyikan nada setelah sesi pomodoro", s.PomodoroSound, (x, v) => x.PomodoroSound = v);
        Toggle("Kirim juga sebagai notifikasi Windows", s.PomodoroDesktop, (x, v) => x.PomodoroDesktop = v);
        Note("Notifikasi Windows berlaku untuk timer dan pomodoro, dan tetap tersimpan di pusat notifikasi.");
    }

    private void BuildShelf()
    {
        var s = _settings.Current;
        Header("Rak dan clipboard");
        Choice("Tampilan", [("Bento", ShelfStyle.Bento), ("Klasik", ShelfStyle.Classic)], s.ShelfStyle, (x, v) => x.ShelfStyle = v);
        Toggle("Mulai dengan rak kosong", s.ShelfStartEmpty, (x, v) => x.ShelfStartEmpty = v);
        Header("Riwayat salinan");
        Toggle("Catat teks yang disalin", s.ClipboardEnabled, (x, v) => x.ClipboardEnabled = v);
        Toggle("Catat juga gambar yang disalin", s.ClipboardImages, (x, v) => x.ClipboardImages = v);
        Note("Riwayat hanya ada di memori dan hilang saat HanzDeck ditutup. Isi yang ditandai rahasia oleh pengelola kata sandi tidak dicatat.");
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
        Toggle("Lirik menyala mengikuti lagu", s.LyricsGlow, (x, v) => x.LyricsGlow = v);
        Note("Hurufnya menyala bertahap seperti karaoke, dan latar notch mengikuti warna sampul. Waktu tiap hurufnya perkiraan.");
        Range("Koreksi waktu lirik", -5000, 5000, 100, T(" ms"), s.LyricsOffsetMs, (x, v) => x.LyricsOffsetMs = v, 74);
        Header("Lirik melayang");
        Toggle("Tampilkan lirik melayang", s.FloatingLyrics, (x, v) => x.FloatingLyrics = v);
        Choice("Latar lirik", [("Tanpa latar, hanya teks", LyricsBack.None), ("Kaca dari sampul lagu", LyricsBack.Glass), ("Polos", LyricsBack.Solid)], s.LyricsBack, (x, v) => { x.LyricsBack = v; Dispatcher.BeginInvoke(Build); });
        if (s.LyricsBack != LyricsBack.None) Range("Kepekatan latar lirik", 20, 100, 5, "%", s.LyricsBackOpacity, (x, v) => x.LyricsBackOpacity = v);
        Choice("Warna huruf", [("Putih", LyricsInk.White), ("Warna aksen", LyricsInk.Accent), ("Warna sampul", LyricsInk.Cover)], s.LyricsInk, (x, v) => x.LyricsInk = v);
        Choice("Sampul dan tombol musik", [("Saat ditunjuk", LyricsHeader.Hover), ("Selalu", LyricsHeader.Always), ("Tidak ditampilkan", LyricsHeader.Never)], s.LyricsHeader, (x, v) => x.LyricsHeader = v);
        Choice("Baris yang tampil", [("1", 1), ("3", 3), ("5", 5), ("7", 7)], s.LyricsLines, (x, v) => x.LyricsLines = v);
        Range("Ukuran huruf lirik", 18, 44, 1, " px", s.LyricsSize, (x, v) => x.LyricsSize = v);
        Range("Lebar lirik", 420, 1100, 20, " px", s.LyricsWidth, (x, v) => x.LyricsWidth = v, 74);
        Toggle("Rata tengah", s.LyricsCentered, (x, v) => x.LyricsCentered = v);
        Toggle("Buramkan baris lain", s.LyricsBlur, (x, v) => x.LyricsBlur = v);
        Toggle("Kunci lirik melayang (klik tembus)", s.FloatingLyricsLocked, (x, v) => x.FloatingLyricsLocked = v);
        Note("Selama tidak dikunci, liriknya bisa diseret ke mana saja. Kuncinya juga bisa dibuka dengan klik kanan ikon HanzDeck di dekat jam.");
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

    private void Choice<TValue>(string label, (string Text, TValue Value)[] options, TValue current, Action<AppSettings, TValue> set)
    {
        var box = new ComboBox { Width = 222 };
        foreach (var option in options) box.Items.Add(T(option.Text));
        box.SelectedIndex = Array.FindIndex(options, o => EqualityComparer<TValue>.Default.Equals(o.Value, current));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) _settings.Update(s => set(s, options[box.SelectedIndex].Value));
        };
        Row(label, box, box);
    }

    private static string Hour(int hour) => L.Clock(DateTime.Today.AddHours(hour));

    private FrameworkElement Range(string label, int min, int max, int step, string unit, int current, Action<AppSettings, int> set, double valueWidth = 50) =>
        Range(label, min, max, step, v => L.Fixed(v + unit), current, set, valueWidth);

    private FrameworkElement Range(string label, int min, int max, int step, Func<int, string> text, int current, Action<AppSettings, int> set,
        double valueWidth = 64, Func<AppSettings, int>? read = null, int? keyStep = null)
    {
        var value = new TextBlock { Text = text(current), MinWidth = Math.Max(62, valueWidth), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 0, 0), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = current, Width = 160,
            TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = keyStep ?? step, LargeChange = (keyStep ?? step) * 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        SliderGrip(slider);
        bool syncing = false;
        if (_into is null && read is not null) _refreshValues.Add(() =>
        {
            // Posisi notch juga berubah lewat seret, jam akhir mengikuti batas jam mulai.
            syncing = true;
            try { slider.Value = read(_settings.Current); }
            finally { syncing = false; }
        });
        slider.ValueChanged += (_, e) =>
        {
            int v = (int)Math.Round(e.NewValue);
            value.Text = text(v);
            if (!syncing) _settings.Update(s => set(s, v));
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
        var box = new SettingsSwitch { IsChecked = current, MinWidth = 0 };
        box.WhenToggled(on => _settings.Update(s => set(s, on)));
        Row(label, box, box);
    }

    // Disimpan saat selesai mengetik; isi yang tidak sah dikembalikan ke nilai sebelumnya.
    private void Entry(string label, string hint, string current, Action<AppSettings, string> set, Func<string, bool> valid)
    {
        var box = new TextBox { Text = current, Width = 260, VerticalAlignment = VerticalAlignment.Center }.Own();
        var ghost = new TextBlock { Text = hint, Opacity = 0.55, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        Hint();
        box.TextChanged += (_, _) => Hint();
        box.LostKeyboardFocus += (_, _) =>
        {
            string text = box.Text.Trim();
            if (text != current && valid(text)) { current = text; _settings.Update(s => set(s, text)); }
            box.Text = current;
        };
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(ghost);
        Row(label, field, box);

        void Hint() => ghost.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
