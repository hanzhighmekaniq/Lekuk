using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Control;
using Lekuk.Windows;

namespace Lekuk.App.Pages;

/// <summary>Pusat Kontrol: sakelar perangkat, penggeser, musik, dan menu daya.</summary>
public sealed class ControlPage : PageView
{
    private const int NotchColumns = 6;
    /// <summary>Di notch, lebar ubinnya selalu sama; pilihan ukuran hanya mengubah tingginya. Kelipatan empat supaya tepat di piksel pada skala 125, 150, dan 175 persen.</summary>
    private const double NotchUnit = 100;
    private const double Gap = 8, NotchSide = (NotchRules.PanelWidth - NotchColumns * NotchUnit - (NotchColumns - 1) * Gap) / 2;
    /// <summary>Sisa ruang di kanan, supaya pembulatan piksel tidak menurunkan ubin terakhir ke baris berikutnya.</summary>
    private const double Spare = 6;
    private const ushort Win = 0x5B, K = 0x4B;

    private readonly int _columns;
    private readonly double _side;
    private readonly Action _leave;
    private readonly Action<Control> _focus;
    private readonly Grid _root;
    private ControlList? _list;
    private readonly WrapPanel _tiles = new();
    private readonly StackPanel _power = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _empty = Make.Text(T("Semua modul disembunyikan. Pilih yang ingin ditampilkan di Pengaturan, bagian Pusat Kontrol."));
    private readonly List<Action> _updates = [];
    private readonly DispatcherTimer _armed = new() { Interval = TimeSpan.FromSeconds(3) };
    private ControlModule[] _modules = [];
    private ControlSize _size;
    private double _height;
    private int _ticks;
    private bool _updating;

    /// <param name="columns">6 di notch, 4 untuk panel ramping di pojok layar.</param>
    /// <param name="leave">Menutup tempat halaman ini berada; bawaannya notch.</param>
    /// <param name="focus">Memberi fokus ke kolom ketik di dalam daftarnya.</param>
    public ControlPage(AppServices app, int columns = NotchColumns, Action? leave = null, Action<Control>? focus = null) : base(app)
    {
        (_columns, _side, _leave, _focus) = (columns, columns == NotchColumns ? NotchSide : 16, leave ?? (() => App.CloseNotch()), focus ?? (box => App.FocusField(box)));
        var root = _root = new Grid { Margin = new Thickness(_side, 4, _side - Gap, 0) };
        _tiles.VerticalAlignment = _empty.VerticalAlignment = VerticalAlignment.Top;
        _tiles.Margin = new Thickness(0, 0, -Spare, 0);
        _empty.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(_tiles);
        root.Children.Add(_power);
        root.Children.Add(_empty);
        Content = root;
        _armed.Tick += (_, _) => BuildPower();
        App.System.Changed += Update;
        App.Media.Changed += Update;
        App.Settings.Changed += () => { Shade(); if (!Same()) Build(); Update(); };
        App.ThemeChanged += () => { Shade(); Build(); };
        Shade();
        Build();
        ShowPower(false);
    }

    private bool InNotch => _columns == NotchColumns;
    private (double W, double H) Unit => _size switch { ControlSize.Small => (InNotch ? NotchUnit : 88, 54), ControlSize.Large => (InNotch ? NotchUnit : 112, 76), _ => (InNotch ? NotchUnit : 100, 64) };
    protected override double PageWidth => _columns * Unit.W + (_columns - 1) * Gap + 2 * _side;
    public override double PageHeight => _list is { } list ? 50 + 4 + list.Tall + 10 : _power.Visibility == Visibility.Visible ? 190 : _height;

    public override void Refresh()
    {
        // Hotspot dan radio bisa diubah dari tempat lain tanpa pemberitahuan.
        if (IsShown && _ticks++ % 3 == 0) _ = App.System.RefreshAsync();
        _list?.Tick();
        Update();
    }

    protected override void OnShown() => _ticks = 0;
    protected override void OnHidden() => ShowList(null);

    public override bool OnEscape()
    {
        if (_power.Visibility != Visibility.Visible && _list is null) return false;
        ShowList(null);
        return true;
    }

    /// <summary>Daftar yang sedang menggantikan ubin; null bila ubinnya yang tampil.</summary>
    public ControlModule? Shown { get; private set; }

    /// <summary>Mengganti ubin dengan daftar Wi-Fi, Bluetooth, perangkat suara, atau proyeksi; null mengembalikan ubinnya.</summary>
    public void ShowList(ControlModule? module)
    {
        ShowPower(false);
        if (module is not { } wanted) return;
        Action back = () => ShowList(null);
        _list = wanted switch { ControlModule.Wifi => new WifiList(App, back, _focus), ControlModule.Bluetooth => new BluetoothList(App, back), ControlModule.Sound => new SoundList(App, back), _ => new ProjectList(App, back) };
        Shown = wanted;
        _tiles.Show(false);
        _empty.Show(false);
        _root.Children.Add(_list);
        _list.Start();
        RequestResize();
    }

    public void ShowPower(bool show)
    {
        _armed.Stop();
        if (_list is not null) { _list.Stop(); _root.Children.Remove(_list); (_list, Shown) = (null, null); }
        if (show) BuildPower();
        _power.Show(show);
        _tiles.Show(!show);
        _empty.Show(!show && _modules.Length == 0);
        RequestResize();
    }

    // Warna ubin di halaman ini menutupi warna "Soft" bersama, dengan kepekatan pilihan pengguna.
    private void Shade()
    {
        int share = App.Settings.Current.ControlOpacity;
        if (share == 100 || Application.Current.Resources["Soft"] is not SolidColorBrush soft) { Resources.Remove("Soft"); return; }
        var color = soft.Color;
        color.A = (byte)(color.A * share / 100);
        if (Resources["Soft"] is SolidColorBrush now && now.Color == color) return;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Resources["Soft"] = brush;
    }

    private bool Same() => _size == App.Settings.Current.ControlSize && _modules.SequenceEqual(App.Settings.Current.ControlModules);

    private void Build()
    {
        (_size, _modules) = (App.Settings.Current.ControlSize, App.Settings.Current.ControlModules);
        _updates.Clear();
        _tiles.Children.Clear();
        foreach (var module in _modules) _tiles.Children.Add(Tile(module));
        _empty.Show(_modules.Length == 0 && _list is null);
        _tiles.Measure(new Size(_columns * (Unit.W + Gap), double.PositiveInfinity));
        _height = 50 + 4 + Math.Max(_tiles.DesiredSize.Height, 60) + 10;
        Update();
        RequestResize();
    }

    private void Update()
    {
        if (_updating) return;
        _updating = true;
        foreach (var update in _updates) update();
        _updating = false;
    }

    private FrameworkElement Tile(ControlModule module)
    {
        var system = App.System;
        return module switch
        {
            ControlModule.Wifi => Wide("\uE701", "Wi-Fi", () => system.Radios.Wifi, system.SetWifiAsync,
                () => system.Network is { IsWifi: true } n ? n.Name : T("Tidak tersambung"), module),
            ControlModule.Bluetooth => Wide("\uE702", "Bluetooth", () => system.Radios.Bluetooth, system.SetBluetoothAsync, () => T("Aktif"), module),
            ControlModule.Hotspot => Toggle("\uE88A", T("Hotspot"), () => system.Hotspot, system.SetHotspotAsync, T("Membagikan internet komputer ini")),
            ControlModule.Airplane => Toggle("\uE709", T("Mode pesawat"), () => system.Radios is { Wifi: null, Bluetooth: null } ? null : system.IsAirplane, system.SetAirplaneAsync, T("Mematikan Wi-Fi dan Bluetooth sekaligus")),
            ControlModule.Mute => Toggle("\uE74F", T("Senyap"), () => system.Audio.Volume is null ? null : system.Audio.Muted, Now(system.SetMuted)),
            ControlModule.Quiet => Toggle("\uE708", T("Mode tenang"), () => App.Settings.Current.QuietMode, Now(on => App.Settings.Update(s => s.QuietMode = on)), T("Mematikan peringatan dan suara dari HanzDeck")),
            ControlModule.DarkMode => Toggle("\uE793", T("Mode gelap"), () => !system.IsLight, Now(on => system.SetLight(!on)), T("Tema gelap untuk Windows dan aplikasi")),
            ControlModule.Lock => Command("\uE72E", T("Kunci"), PowerActions.Lock, T("Mengunci Windows")),
            ControlModule.Capture => Command("\uE722", T("Tangkap layar"), () => { _leave(); _ = App.Capture.AreaAsync(); }, T("Pilih area, jendela, atau seluruh layar")),
            ControlModule.Power => Command("\uE7E8", T("Daya"), () => ShowPower(true), T("Tidur, mulai ulang, atau matikan")),
            ControlModule.Cast => Command("\uEC15", T("Cast"), () => InputSender.Press(Win, K), T("Menampilkan layar ini di perangkat lain")),
            ControlModule.Project => Command("\uEBC6", T("Proyeksi"), () => ShowList(module), T("Memilih tampilan saat memakai monitor kedua")),
            ControlModule.Display => Slider(T("Kecerahan layar"), () => system.Brightness, v => system.SetBrightness((int)v), () => ("\uE706", T("Kecerahan layar")), () => Shell.Open("ms-settings:display")),
            ControlModule.Sound => Slider(T("Volume"), () => system.Audio.Volume is float v ? Math.Round(v * 100) : null, v => system.SetVolume((float)v / 100),
                () => (system.Audio.Muted ? "\uE74F" : HudService.VolumeIcon(system.Audio.Volume ?? 0), system.Audio.Muted ? T("Bunyikan") : T("Senyapkan")), () => system.SetMuted(!system.Audio.Muted), module),
            _ => Music(),
        };
    }

    private T Sized<T>(T element, int units) where T : FrameworkElement
    {
        (element.Width, element.Height, element.Margin) = (units * Unit.W + (units - 1) * Gap, Unit.H, new Thickness(0, 0, Gap, Gap));
        return element;
    }

    private static Func<bool, Task<bool>> Now(Action<bool> set) => on => { set(on); return Task.FromResult(true); };

    private Button Command(string icon, string label, Action click, string tip)
    {
        var button = Make.Clickable(Face(icon, label), click, "SoftButton");
        button.Padding = new Thickness(0);
        button.ToolTip = tip;
        AutomationProperties.SetName(button, label);
        return Sized(button, 1);
    }

    private ToggleButton Toggle(string icon, string label, Func<bool?> state, Func<bool, Task<bool>> set, string? tip = null) =>
        Sized(Switch(Face(icon, label), label, state, set, tip), 1);

    private StackPanel Face(string icon, string label)
    {
        var glyph = Make.Glyph(icon, _size == ControlSize.Large ? 21 : 18);
        var text = Make.Text(label, null, _size == ControlSize.Large ? 13 : 12);
        (text.HorizontalAlignment, text.TextTrimming, text.Margin) = (HorizontalAlignment.Center, TextTrimming.CharacterEllipsis, new Thickness(4, _size == ControlSize.Small ? 5 : 7, 4, 0));
        var face = new StackPanel();
        face.Children.Add(glyph);
        face.Children.Add(text);
        return face;
    }

    /// <summary>Sakelar yang baru berubah setelah perangkatnya benar-benar berubah.</summary>
    private ToggleButton Switch(FrameworkElement face, string label, Func<bool?> state, Func<bool, Task<bool>> set, string? tip)
    {
        var button = new ToggleButton { Content = face, Padding = new Thickness(0) };
        button.SetResourceReference(StyleProperty, "SoftButton");
        ToolTipService.SetShowOnDisabled(button, true);
        AutomationProperties.SetName(button, label);
        bool busy = false;
        button.Click += async (_, e) =>
        {
            e.Handled = true;
            bool want = state() != true;
            button.IsChecked = state();
            if (busy) return;
            busy = true;
            button.Opacity = 0.6;
            bool ok = await set(want);
            busy = false;
            button.Opacity = 1;
            Update();
            if (!ok) App.Hud.Show(new("\uE783", T("Windows menolak mengubah {0}", label), Warn: true));
        };
        _updates.Add(() =>
        {
            bool? on = state();
            button.IsEnabled = on is not null;
            button.IsChecked = on == true;
            button.ToolTip = on is null ? T("Tidak tersedia di perangkat ini sekarang") : tip;
            button.SetResourceReference(BackgroundProperty, on == true ? "Accent" : "Soft");
            button.SetResourceReference(ForegroundProperty, on == true ? "OnAccent" : "Fg");
        });
        return button;
    }

    private Grid Wide(string icon, string label, Func<bool?> state, Func<bool, Task<bool>> set, Func<string> detail, ControlModule list)
    {
        var glyph = Make.Glyph(icon, _size == ControlSize.Large ? 22 : 19);
        glyph.Margin = new Thickness(16, 0, 12, 0);
        var name = Make.Text(label, null, 13.5);
        name.FontWeight = FontWeights.SemiBold;
        var status = Make.Text("", null, 12);
        status.Opacity = 0.8;
        name.TextTrimming = status.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        text.Children.Add(status);
        var face = new DockPanel { Margin = new Thickness(0, 0, 38, 0) };
        face.Children.Add(glyph);
        face.Children.Add(text);
        var button = Switch(face, label, state, set, null);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;

        var more = Make.IconButton("\uE76C", T("Pilih {0}", label), () => ShowList(list));
        Direction.Turn(more);
        (more.HorizontalAlignment, more.FontSize, more.Margin) = (HorizontalAlignment.Right, 11, new Thickness(0, 0, 4, 0));
        _updates.Add(() =>
        {
            status.Text = state() switch { null => T("Tidak tersedia"), false => T("Mati"), _ => detail() };
            more.SetResourceReference(ForegroundProperty, state() == true ? "OnAccent" : "Fg");
        });
        var grid = new Grid();
        grid.Children.Add(button);
        grid.Children.Add(more);
        return Sized(grid, 2);
    }

    private Border Slider(string label, Func<double?> value, Action<double> set, Func<(string Icon, string Label)> button, Action click, ControlModule? list = null)
    {
        var icon = Make.IconButton("", label, () => { if (list is { } choices) ShowList(choices); else click(); });
        Button? mute = null;
        icon.Margin = new Thickness(6, 0, 4, 0);
        var number = Make.Text("", null, 13);
        (number.Width, number.TextAlignment, number.Margin) = (40, TextAlignment.Right, new Thickness(8, 0, 14, 0));
        number.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        var slider = new Slider { Maximum = 100, SmallChange = 2, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center };
        slider.SetResourceReference(StyleProperty, "NotchSlider");
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) => { if (!_updating) { set(Math.Round(e.NewValue)); number.Text = $"{Math.Round(e.NewValue)}%"; } };
        slider.PreviewMouseWheel += (_, e) => { slider.Value += Math.Sign(e.Delta) * 2; e.Handled = true; };
        _updates.Add(() =>
        {
            double? now = value();
            slider.IsEnabled = now is not null;
            // Jangan melawan tangan pengguna yang sedang menggeser.
            if (!slider.IsMouseCaptureWithin) slider.Value = now ?? 0;
            number.Text = now is null ? "" : $"{Math.Round(slider.Value)}%";
            var (glyph, name) = button();
            icon.Content = glyph;
            string hint = list is null ? name : T("Pilih perangkat suara");
            icon.ToolTip = hint;
            AutomationProperties.SetName(icon, hint);
            if (mute is not null)
            {
                mute.Content = App.System.Audio.Muted ? "\uE995" : "\uE74F";
                mute.ToolTip = name;
                AutomationProperties.SetName(mute, name);
            }
        });
        var panel = new DockPanel();
        DockPanel.SetDock(number, Dock.Right);
        panel.Children.Add(icon);
        if (list is not null)
        {
            mute = Make.IconButton("\uE74F", T("Senyapkan"), click);
            mute.Margin = new Thickness(-8, 0, 4, 0);
            DockPanel.SetDock(mute, Dock.Right);
            panel.Children.Add(mute);
        }
        panel.Children.Add(number);
        panel.Children.Add(slider);
        return Sized(Card(panel), InNotch ? 3 : _columns);
    }

    private Border Music()
    {
        var brush = new ImageBrush { Stretch = Stretch.UniformToFill };
        double side = Unit.H - 20;
        var cover = new Border { Width = side, Height = side, CornerRadius = new CornerRadius(8), Background = brush, Margin = new Thickness(10, 0, 0, 0) }.Drawn();
        var glyph = Make.Glyph("\uE8D6", 19);
        glyph.Margin = new Thickness(16, 0, 2, 0);
        var title = Make.Text("", null, 13.5).Own();
        title.FontWeight = FontWeights.SemiBold;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var artist = Make.Text("", "Dim", 12).Own();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) };
        text.Children.Add(title);
        text.Children.Add(artist);
        var previous = Make.IconButton("\uE892", T("Lagu sebelumnya"), () => _ = App.Media.Previous());
        var play = Make.IconButton("\uE768", T("Putar"), () => _ = App.Media.PlayPause());
        var next = Make.IconButton("\uE893", T("Lagu berikutnya"), () => _ = App.Media.Next());
        next.Margin = new Thickness(0, 0, 8, 0);
        var panel = new DockPanel();
        foreach (var b in new[] { next, play, previous }) { DockPanel.SetDock(b, Dock.Right); panel.Children.Add(b); }
        panel.Children.Add(cover);
        panel.Children.Add(glyph);
        panel.Children.Add(text);
        _updates.Add(() =>
        {
            var media = App.Media.Current;
            brush.ImageSource = App.Media.Cover;
            cover.Show(App.Media.Cover is not null);
            glyph.Show(App.Media.Cover is null);
            title.Text = media?.Title ?? T("Tidak ada lagu");
            artist.Text = media?.Artist ?? "";
            artist.Show(artist.Text.Length > 0);
            foreach (var b in new[] { previous, play, next }) b.Show(media is not null);
            previous.IsEnabled = media?.CanPrevious == true;
            next.IsEnabled = media?.CanNext == true;
            MusicPage.ShowPlayState(play, media?.IsPlaying == true);
        });
        return Sized(Card(panel), 4);
    }

    private static Border Card(UIElement content)
    {
        var card = new Border { Child = content, CornerRadius = new CornerRadius(10) };
        card.SetResourceReference(Border.BackgroundProperty, "Soft");
        return card;
    }

    private void BuildPower()
    {
        _armed.Stop();
        _power.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var back = Make.IconButton("\uE72B", T("Kembali"), () => ShowPower(false));
        Direction.Turn(back);
        back.Margin = new Thickness(-8, 0, 4, 0);
        head.Children.Add(back);
        head.Children.Add(Make.Text(T("Daya"), "Strong"));
        _power.Children.Add(head);
        var row = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, Gap, 0) };
        row.Children.Add(Item("\uE72E", T("Kunci"), PowerActions.Lock, false));
        row.Children.Add(Item("\uE708", T("Tidur"), PowerActions.Sleep, false));
        row.Children.Add(Item("\uF3B1", T("Keluar akun"), PowerActions.SignOut, true));
        row.Children.Add(Item("\uE777", T("Mulai ulang"), PowerActions.Restart, true));
        row.Children.Add(Item("\uE7E8", T("Matikan"), PowerActions.ShutDown, true));
        _power.Children.Add(row);

        // Yang menutup pekerjaan pengguna butuh klik kedua dalam tiga detik.
        Button Item(string icon, string label, Action run, bool confirm)
        {
            var face = Face(icon, label);
            Button button = null!;
            long armed = 0;
            button = Make.Clickable(face, () =>
            {
                if (armed > 0 && Environment.TickCount64 - armed < PowerMenu.Settle.TotalMilliseconds) return; // klik kedua dari klik ganda
                if (confirm && armed == 0)
                {
                    BuildPowerFace(face, T("Klik lagi"));
                    armed = Environment.TickCount64;
                    button.Background = Theme.DeepRed;
                    button.Foreground = Brushes.White;
                    AutomationProperties.SetName(button, T("Klik lagi untuk {0}", Inline(label)));
                    _armed.Stop();
                    _armed.Start();
                    return;
                }
                ShowPower(false);
                _leave();
                run();
            }, "SoftButton");
            (button.Height, button.Padding, button.Margin) = (68, new Thickness(0), new Thickness(0, 0, Gap, 0));
            AutomationProperties.SetName(button, label);
            return button;
        }

        static void BuildPowerFace(StackPanel face, string text) => ((TextBlock)face.Children[1]).Text = text;
    }
}
