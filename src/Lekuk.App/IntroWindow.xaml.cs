using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Desk;
using Lekuk.Core.Docking;

namespace Lekuk.App;

/// <summary>Pilihan awal dalam empat langkah. Notch di bagian atasnya hidup, jadi setiap pilihan langsung terlihat.</summary>
public partial class IntroWindow : Window
{
    private sealed record Step(string Title, string Text, Action Build);

    /// <summary>Sapaan dalam semua bahasa, bergantian di langkah pertama.</summary>
    private static readonly string[] Greetings = ["Halo", "Hello", "Hola", "Olá", "Привет", "Merhaba", "Cześć", "مرحبًا"];

    private readonly AppServices _app;
    private readonly bool _first;
    private readonly DispatcherTimer _hello = new() { Interval = TimeSpan.FromSeconds(2.2) };
    private readonly Step[] _steps;
    private NotchDemo? _demo;
    private AppSettings _base;
    private string? _preset;
    private int _step, _greeting;

    /// <param name="first">Lekuk baru dipasang, jadi belum ada pilihan yang perlu dipertahankan.</param>
    public IntroWindow(AppServices app, bool first)
    {
        (_app, _first) = (app, first);
        _base = app.Settings.Current.Clone();
        ThemeMode = ThemeMode.System;
        InitializeComponent();
        _steps =
        [
            new("Selamat datang di HanzDeck", "Notch di tepi atas layar, berisi jam, musik, tugas, dan alat lain yang sering dipakai. Mulai dengan memilih bahasa.", BuildLanguage),
            new("Pilih titik awalnya", "Setiap susunan bisa diubah lagi kapan saja di Pengaturan.", BuildPreset),
            new("Sesuaikan tampilannya", "Contoh di atas langsung berubah mengikuti pilihan Anda.", BuildLook),
            new("Terakhir", "Hanya cara membuka yang perlu dipilih. Yang lain boleh dilewati dan bisa diatur nanti.", BuildRest),
        ];
        Stage.SizeChanged += (_, _) => Stage.Clip = new RectangleGeometry(new Rect(0, 0, Stage.ActualWidth, Stage.ActualHeight), 14, 14);
        BackButton.Click += (_, _) => Go(_step - 1);
        NextButton.Click += (_, _) => { if (_step == _steps.Length - 1) Close(); else Go(_step + 1); };
        _hello.Tick += (_, _) => Greet();
        Closed += (_, _) =>
        {
            _hello.Stop();
            _app.Settings.Update(_ => { }); // tersimpan walau tidak ada yang diubah, jadi pengenalan tidak muncul lagi
            _app.Settings.Flush();
        };
        foreach (string color in new[] { "#0A84FF", "#34C759", "#FF9F0A", "#FF6482", "#BF5AF2", "#64D2FF" })
            MiniIcons.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Margin = new Thickness(4, 0, 4, 0), Background = (Brush)new BrushConverter().ConvertFromString(color)! });
        PaintScenery();
        Restage();
        Go(0);
    }

    /// <summary>Untuk pemeriksa tampilan.</summary>
    internal int StepCount => _steps.Length;
    internal void Go(int step)
    {
        _step = Math.Clamp(step, 0, _steps.Length - 1);
        var now = _steps[_step];
        (Heading.Text, Body.Text) = (T(now.Title), T(now.Text));
        Progress.Text = T("Langkah {0} dari {1}", _step + 1, _steps.Length);
        BackButton.Content = T("Kembali");
        BackButton.Visibility = _step > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = _step == _steps.Length - 1 ? T("Mulai pakai HanzDeck") : T("Lanjut");
        AutomationProperties.SetName(this, $"{T(now.Title)}. {Progress.Text}");
        Choices.Children.Clear();
        now.Build();

        _hello.IsEnabled = _step == 0;
        if (_step == 0) { _greeting = Math.Max(0, Array.IndexOf(Greetings, T("Halo"))); Greet(); } else _demo!.Greeting = null;
        _demo!.IsOpen = _step == 2;
        ShowDesk();
    }

    private async void PaintScenery() =>
        Scenery.ImageSource = await Painter.Run(() => Images.FromPixels(WallpaperPainter.Paint(new(WallpaperKind.Gradient, 6, 4, 14), 1050, 365), 1050, 365));

    // Dibuat ulang saat bahasanya berganti, karena teksnya dibaca sekali saat dibangun.
    private void Restage()
    {
        if (_demo is not null) Stage.Children.Remove(_demo);
        _demo = new NotchDemo(_app);
        Stage.Children.Insert(2, _demo);
        this.Reads();
        Stage.Drawn();
    }

    private void Greet()
    {
        _demo!.Greeting = Greetings[_greeting % Greetings.Length];
        _greeting++;
    }

    /// <summary>Dock dan bar atas kecil, serta ajakan mencoba, sesuai langkahnya.</summary>
    private void ShowDesk()
    {
        var s = _app.Settings.Current;
        MiniBar.Visibility = s.BarOn ? Visibility.Visible : Visibility.Collapsed;
        MiniDock.Visibility = s.DockOn && _step is 1 or 2 && s.DockOn ? Visibility.Visible : Visibility.Collapsed;
        Tip.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        TipText.Text = s.Trigger == NotchTrigger.Hover ? T("Coba arahkan mouse ke notch di atas") : T("Coba klik notch di atas");
    }

    private void BuildLanguage()
    {
        var s = _app.Settings.Current;
        var grid = new UniformGrid { Columns = 3 };
        foreach (var language in L.Available)
            grid.Children.Add(Tile(language.Name, "bahasa", L.Current == language, () =>
            {
                if (L.Current == language) return;
                _app.Settings.Update(x => x.Language = language.Id);
                L.Use(language.Id, CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
                Restage();
                Go(0);
            }));
        Choices.Children.Add(grid);
        Choices.Children.Add(Line("Format jam", Tiles("jam", s.Clock, (x, v) => x.Clock = v, ("Ikuti Windows", ClockStyle.Auto), ("24 jam", ClockStyle.Hours24), ("12 jam", ClockStyle.Hours12))));
    }

    private void BuildPreset()
    {
        if (_preset is null) _base = _app.Settings.Current.Clone();
        var note = new TextBlock { FontSize = 13, Opacity = 0.78, TextWrapping = TextWrapping.Wrap, MinHeight = 36, Margin = new Thickness(2, 6, 8, 0) };
        var grid = new UniformGrid { Columns = 3 };
        string keep = _first ? "Biasa" : "Seperti sekarang", keepNote = _first ? "Notch lengkap saja. Dock dan bar atas bisa dinyalakan kapan saja." : "Semua pengaturan tetap seperti sekarang.";
        Add(keep, keepNote, null);
        foreach (var preset in SettingsPreset.All) Add(preset.Name, preset.Note, preset.Apply);
        Choices.Children.Add(grid);
        Choices.Children.Add(note);

        void Add(string name, string about, Action<AppSettings>? change)
        {
            bool chosen = (_preset ?? keep) == name;
            if (chosen) note.Text = T(about);
            grid.Children.Add(Tile(T(name), "susunan", chosen, () =>
            {
                (_preset, note.Text) = (name, T(about));
                var next = _base.Clone();
                change?.Invoke(next);
                _app.Settings.Replace(next);
                ShowDesk();
            }));
        }
    }

    private void BuildLook()
    {
        var s = _app.Settings.Current;
        Choices.Children.Add(Line("Tema", Tiles("tema", s.Theme, (x, v) => x.Theme = v, ("Gelap", NotchTheme.Dark), ("Terang", NotchTheme.Light), ("Ikuti Windows", NotchTheme.Windows))));
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (name, color) in new[] { ("Hijau", "#34C759"), ("Biru", "#0A84FF"), ("Jingga", "#FF9F0A"), ("Merah muda", "#FF6482"), ("Ungu", "#BF5AF2") })
        {
            var swatch = new RadioButton { GroupName = "aksen", Style = null, Template = SettingsWindow.SwatchTemplate([color, color]), IsChecked = s.Accent == color, ToolTip = T(name), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 6, 0) };
            AutomationProperties.SetName(swatch, T(name));
            swatch.Checked += (_, _) => _app.Settings.Update(x => x.Accent = color);
            colors.Children.Add(swatch);
        }
        Choices.Children.Add(Line("Warna aksen", colors));
        Choices.Children.Add(Line("Gaya", Tiles("gaya", (s.Style, s.Backdrop), (x, v) => (x.Style, x.Backdrop) = v, ("Klasik", (NotchStyle.Attached, NotchBackdrop.Plain)), ("Kaca buram", (NotchStyle.Attached, NotchBackdrop.Glass)), ("Melayang", (NotchStyle.Floating, NotchBackdrop.Plain)))));
    }

    private void BuildRest()
    {
        var s = _app.Settings.Current;
        Choices.Children.Add(Line("Buka dengan", Tiles("buka", s.Trigger, (x, v) => { x.Trigger = v; Dispatcher.BeginInvoke(ShowDesk); }, ("Arahkan mouse", NotchTrigger.Hover), ("Klik", NotchTrigger.Click))));

        var start = new CheckBox { IsChecked = SettingsWindow.StartsWithWindows, Content = T("Mulai saat masuk Windows"), IsEnabled = _app.Folder == AppServices.DefaultFolder, Margin = new Thickness(0, 0, 0, 8) };
        start.WhenToggled(on => SettingsWindow.SetStartsWithWindows(on));
        Choices.Children.Add(Line("", start));

        var place = new Button { Content = s.Place is { } now ? now.Name : T("Pilih kota") };
        place.Click += (_, _) =>
        {
            if (PlacePicker.Pick(_app, this) is not { } chosen) return;
            _app.Settings.Update(x => x.Place = chosen);
            place.Content = chosen.Name;
        };
        Choices.Children.Add(Line("Kota untuk cuaca dan jadwal salat", place));

        var ai = new Button { Content = _app.Ai.Connection == AiConnection.NotConnected ? T("Hubungkan") : T("Terhubung") , IsEnabled = _app.Ai.Connection == AiConnection.NotConnected };
        ai.Click += (_, _) =>
        {
            AiConnectDialog.Toggle(_app.Ai, this);
            bool on = _app.Ai.Connection != AiConnection.NotConnected;
            (ai.Content, ai.IsEnabled) = (on ? T("Terhubung") : T("Hubungkan"), !on);
        };
        Choices.Children.Add(Line("Status Claude Code di notch", ai));
    }

    /// <summary>Label di kiri, pilihannya di kanan.</summary>
    private static FrameworkElement Line(string label, FrameworkElement editor)
    {
        var line = new Grid { MinHeight = 46 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(new TextBlock { Text = label.Length > 0 ? T(label) : "", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 8) });
        editor.HorizontalAlignment = HorizontalAlignment.Left;
        editor.VerticalAlignment = VerticalAlignment.Center;
        if (editor is Button) editor.Margin = new Thickness(0, 0, 0, 8);
        if (label.Length > 0) AutomationProperties.SetName(editor, editor is Button { Content: string text } ? $"{T(label)}, {text}" : T(label));
        Grid.SetColumn(editor, 1);
        line.Children.Add(editor);
        return line;
    }

    private FrameworkElement Tiles<TValue>(string group, TValue current, Action<AppSettings, TValue> set, params (string Text, TValue Value)[] options)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (text, value) in options)
            panel.Children.Add(Tile(T(text), group, EqualityComparer<TValue>.Default.Equals(value, current), () => _app.Settings.Update(x => set(x, value))));
        return panel;
    }

    private RadioButton Tile(string text, string group, bool chosen, Action pick)
    {
        var tile = new RadioButton { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }, GroupName = group, IsChecked = chosen, Style = (Style)FindResource("Tile") };
        AutomationProperties.SetName(tile, text);
        tile.Checked += (_, _) => pick();
        return tile;
    }
}
