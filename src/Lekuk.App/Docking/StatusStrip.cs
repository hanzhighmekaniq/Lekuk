using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Control;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Deretan ikon sistem, nama aplikasi, dan jam; dipakai di bar atas dan di ujung Dock bergaya taskbar.</summary>
public sealed class StatusStrip : StackPanel
{
    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly Window _owner;
    private readonly bool _above;
    private readonly List<Action> _updates = [];
    private BarItem[] _items = [];
    private double _height;

    /// <param name="above">Panelnya muncul ke atas, untuk Dock di bawah layar.</param>
    public StatusStrip(AppServices app, DockHost host, Window owner, bool above)
    {
        (_app, _host, _owner, _above) = (app, host, owner, above);
        Orientation = Orientation.Horizontal;
        PreviewMouseLeftButtonDown += (_, e) => (_press, _pulled) = (e.GetPosition(_owner), PanelOf(e.OriginalSource));
        PreviewMouseMove += OnPull;
        PreviewMouseLeftButtonUp += (_, e) => e.Handled = EndPull(e.GetPosition(_owner).Y);
        LostMouseCapture += (_, e) => { if (e.OriginalSource == this) EndPull(0); };
    }

    /// <summary>Panel Pusat Kontrol di pojok layar; null bila barisnya tidak di bar atas, jadi dibuka di notch.</summary>
    public ShadeAnchor? Shade { get; set; }
    private Point? _press;
    private bool _pulling;
    private Func<ShadeWindow>? _pulled;

    /// <summary>Yang terjadi saat logonya diklik.</summary>
    public Action<Rect> LogoClicked { get; set; } = _ => { };
    /// <summary>Jendela aktif berganti; dipakai untuk mengukur ulang ruang yang tersisa.</summary>
    public event Action? Resized;
    public Flyout? Current { get; private set; }

    public void Build(BarItem[] items, double height)
    {
        (_items, _height) = (items, height);
        _updates.Clear();
        Children.Clear();
        foreach (var item in items) Add(item);
        Refresh();
    }

    public void Refresh() { foreach (var update in _updates) update(); }

    private static string NameOf(BarItem item) => T(BarText.Name(item));

    private void Add(BarItem item)
    {
        switch (item)
        {
            case BarItem.Logo:
                var logo = new Border { Width = 20, Height = 20, Child = StartMark.Create(_app.Settings.Current, 18) };
                Put(item, logo, area => LogoClicked(area));
                break;
            case BarItem.AppName: AddApp(); break;
            case BarItem.Search: Icon(item, () => "\uE721", OpenFinder); break;
            case BarItem.Assistant: Icon(item, () => "\uE8F2", area => OpenPanel(NotchPage.Chat, area)); break;
            case BarItem.Notifications: Icon(item, () => "\uEA8F", area => OpenPanel(NotchPage.Notifications, area)); break;
            case BarItem.Control: Icon(item, () => "\uE9E9", area => OpenControl(area)); break;
            case BarItem.Tray: Icon(item, () => _above ? "\uE70E" : "\uE70D", area => _host.OpenTray(OnScreen(area), _above)); break;
            case BarItem.Wifi:
                Icon(item, () => _app.System.FreshNetwork switch
                {
                    { IsWifi: true, Bars: { } bars } => bars switch { <= 1 => "\uE872", 2 => "\uE873", 3 => "\uE874", _ => "\uE701" },
                    { Online: true } => "\uE839",
                    _ => "\uEB55",
                }, area => OpenControl(area, ControlModule.Wifi), () => _app.System.Network is { Online: true } n ? n.Name : T("Tidak tersambung"), "ms-settings:network");
                break;
            case BarItem.Bluetooth:
                Icon(item, () => "\uE702", area => OpenControl(area, ControlModule.Bluetooth), () => _app.System.Radios.Bluetooth == true ? T("Bluetooth aktif") : T("Bluetooth mati"), "ms-settings:bluetooth",
                    faded: () => _app.System.Radios.Bluetooth != true, hidden: () => _app.System.Radios.Bluetooth is null);
                break;
            case BarItem.Volume: AddVolume(); break;
            case BarItem.Battery: AddBattery(); break;
            case BarItem.Language: AddLanguage(); break;
            case BarItem.Weather: AddWeather(); break;
            case BarItem.Clock: AddClock(); break;
            case BarItem.Cpu: Number(item, "\uE950", () => _app.Stats.Cpu is { } v ? v + "%" : null, 30); break;
            case BarItem.Ram: Number(item, "\uE964", () => _app.Stats.Memory is { } m ? m.Percent + "%" : null, 30); break;
            case BarItem.Temperature:
                Number(item, "\uE9CA", () => { _app.Stats.WantSensors(); return SystemStats.Degrees(_app.Stats.Hardware.Temperature); }, 26, () => T("Suhu dari sensor bawaan komputer"), () => HardwareState.IsHot(_app.Stats.Hardware.Temperature));
                break;
            case BarItem.Gpu:
                Number(item, "\uE7FC", () =>
                {
                    _app.Stats.WantSensors();
                    return _app.Stats.Hardware.Main is { } gpu ? string.Join("  ", new[] { gpu.Load is { } load ? load + "%" : null, SystemStats.Degrees(gpu.Temperature) }.OfType<string>()) : null;
                }, 60, () => string.Join("\n", _app.Stats.Hardware.Gpus.Select(g => g.Name)), () => HardwareState.IsHot(_app.Stats.Hardware.Main?.Temperature));
                break;
            case BarItem.Fan:
                Number(item, "\uE9F5", () => { _app.Stats.WantSensors(); return _app.Stats.Hardware.FanRpm is { } rpm ? $"{rpm} RPM" : null; }, 58, () => string.Join("\n", _app.Stats.Hardware.Fans.Select((rpm, i) => $"{T("Kipas")} {i + 1}: {rpm} RPM")));
                break;
            case BarItem.Network:
                Number(item, "\uE896", () => { _app.Stats.WantDetails(); return _app.Stats.Network is { } n ? SystemStats.SpeedText(n.Down) : null; }, 56);
                break;
        }
    }

    private Button Put(BarItem item, FrameworkElement content, Action<Rect> click, string settings = "")
    {
        Button button = null!;
        button = new Button { Content = content, Height = _height - 4, Padding = new Thickness(7, 0, 7, 0), MinWidth = 30, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Tag = item };
        button.SetResourceReference(StyleProperty, "BarButton");
        bool panel = item is BarItem.Control or BarItem.Wifi or BarItem.Bluetooth or BarItem.Search;
        button.Click += (_, e) => { e.Handled = true; if (!panel && item is not (BarItem.Assistant or BarItem.Notifications or BarItem.Clock or BarItem.Weather or BarItem.Cpu or BarItem.Ram or BarItem.Temperature or BarItem.Gpu or BarItem.Fan)) Shade?.Close(null); click(AreaOf(button)); };
        if (panel) button.MouseWheel += (_, e) =>
        {
            if (Shade is not { } at) return;
            e.Handled = true;
            if (e.Delta > 0) { at.Close(null); return; }
            var window = PanelOf(button)!();
            at.Close(window);
            var area = AreaOf(button);
            window.Anchor(area.X + area.Width / 2);
            window.Open(at.Monitor(), at.Top());
        };
        button.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(button, item, settings); };
        AutomationProperties.SetName(button, NameOf(item));
        ToolTipService.SetPlacement(button, _above ? System.Windows.Controls.Primitives.PlacementMode.Top : System.Windows.Controls.Primitives.PlacementMode.Bottom);
        Children.Add(button);
        return button;
    }

    /// <param name="list">Langsung membuka daftar ini, misalnya jaringan Wi-Fi.</param>
    private void OpenControl(Rect area, ControlModule? list = null)
    {
        if (Shade is not { } at) { _app.OpenPage(NotchPage.Control); return; }
        var window = at.Window();
        at.Close(window);
        window.Anchor(area.X + area.Width / 2);
        var page = (ControlPage)window.Page;
        // Diklik dari daftar lain: isinya saja yang berganti.
        if (window.IsOpen && page.Shown != list) { page.ShowList(list); return; }
        if (!window.IsOpen) page.ShowList(list);
        window.Toggle(at.Monitor(), at.Top());
    }

    private void OpenPanel(NotchPage id, Rect area)
    {
        if (Shade is not { } at || _owner is not BarWindow { Owns: { } bars }) { _app.OpenPage(id); return; }
        var window = bars.Panel(id);
        at.Close(window);
        window.Anchor(area.X + area.Width / 2);
        window.Toggle(at.Monitor(), at.Top());
    }

    private void OpenFinder(Rect area)
    {
        if (Shade is not { } at) { _app.OpenPage(NotchPage.Search); return; }
        var window = at.Finder();
        window.Anchor(area.X + area.Width / 2);
        at.Close(window);
        window.Toggle(at.Monitor(), at.Top());
    }

    /// <summary>Panel yang turun dari ikon di titik ini; selain ikon pencarian, yang turun Pusat Kontrol.</summary>
    private Func<ShadeWindow>? PanelOf(object source)
    {
        for (var d = source as DependencyObject; d is Visual && d != this; d = VisualTreeHelper.GetParent(d))
            if (d is Button { Tag: BarItem.Search }) return Shade?.Finder;
        return Shade?.Window;
    }

    // Ikonnya ditarik ke bawah seperti di ponsel: panelnya mengikuti mouse.
    private void OnPull(object sender, MouseEventArgs e)
    {
        if (Shade is not { } at || _press is not { } from || _pulled?.Invoke() is not { } window) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndPull(0); return; }
        var moved = e.GetPosition(_owner) - from;
        if (!_pulling && (moved.Y < 8 || moved.Y < Math.Abs(moved.X) || window.IsOpen)) return;
        // Tombol yang tertekan kehilangan mouse, jadi tarikan tidak ikut dihitung sebagai klik.
        if (!_pulling) { _pulling = true; at.Close(window); window.Anchor(from.X); CaptureMouse(); }
        window.Pull(at.Monitor(), at.Top(), Math.Max(0, moved.Y));
        e.Handled = true;
    }

    /// <returns>Baru saja ditarik, jadi lepasnya tombol mouse bukan klik.</returns>
    private bool EndPull(double y)
    {
        double down = _press is { } from ? y - from.Y : 0;
        bool pulled = _pulling;
        (_press, _pulling) = (null, false);
        if (!pulled) return false;
        ReleaseMouseCapture();
        _pulled?.Invoke().LetGo(down);
        return true;
    }

    private Rect AreaOf(FrameworkElement element) => element.TransformToAncestor(_owner).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private ScreenRect OnScreen(Rect area)
    {
        Point start = _owner.PointToScreen(area.TopLeft), end = _owner.PointToScreen(area.BottomRight);
        return new((int)start.X, (int)start.Y, (int)(end.X - start.X), (int)(end.Y - start.Y));
    }

    private Flyout Panel(double width)
    {
        Current?.Close();
        Current = new Flyout(_owner, width);
        if (_owner is DockWindow dock) Current.Closed += dock.Wake;
        return Current;
    }

    private void Menu(Button button, BarItem item, string settings)
    {
        var menu = Panel(248);
        menu.Title(NameOf(item));
        if (settings.Length > 0) menu.Item("\uE713", T("Pengaturan Windows"), () => Shell.Open(settings));
        if (item == BarItem.Clock) menu.Item("\uE787", T("Buka kalender"), () => OpenPanel(NotchPage.Calendar, AreaOf(button)));
        if (!_above) menu.Item("\uED1A", T("Sembunyikan dari bar"), () => _app.Settings.Update(s => (s.BarLeft, s.BarRight) = ([.. s.BarLeft.Where(i => i != item)], [.. s.BarRight.Where(i => i != item)])));
        menu.Item("\uE713", _above ? T("Pengaturan Dock") : T("Pengaturan bar atas"), () => _app.OpenSettings(_above ? "Dock" : "Bar atas"));
        menu.OpenBeside(AreaOf(button), _above);
    }

    private void Icon(BarItem item, Func<string> icon, Action<Rect> click, Func<string>? tip = null, string settings = "", Func<bool>? faded = null, Func<bool>? hidden = null)
    {
        var glyph = Make.Glyph(icon(), 15);
        var button = Put(item, glyph, click, settings);
        button.ToolTip = NameOf(item);
        _updates.Add(() =>
        {
            Make.Show(button, hidden?.Invoke() != true);
            Text(glyph, icon());
            glyph.Opacity = faded?.Invoke() == true ? 0.45 : 1;
            if (tip is not null && !Equals(button.ToolTip, tip())) { button.ToolTip = tip(); AutomationProperties.SetHelpText(button, tip()); }
        });
    }

    private static void Text(TextBlock block, string text) { if (block.Text != text) block.Text = text; }

    private static TextBlock Label(double size = 13)
    {
        var label = new TextBlock { FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        return label;
    }

    private static StackPanel Line(params UIElement[] parts)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var part in parts) line.Children.Add(part);
        return line;
    }

    /// <param name="width">Lebar tetap untuk angkanya, supaya deretan ikon tidak bergoyang.</param>
    /// <param name="alarm">Angkanya memerah, misalnya karena terlalu panas.</param>
    private void Number(BarItem item, string icon, Func<string?> text, double width, Func<string>? tip = null, Func<bool>? alarm = null)
    {
        var glyph = Make.Glyph(icon, 13);
        var label = Label(12.5);
        (label.Margin, label.Width) = (new Thickness(5, 0, 0, 0), width);
        System.Windows.Documents.Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
        var button = Put(item, Line(glyph, label), item == BarItem.Network ? OpenNetwork : area => OpenPanel(NotchPage.System, area));
        button.ToolTip = NameOf(item);
        _updates.Add(() =>
        {
            string? now = text();
            Make.Show(button, now is not null);
            Text(label, now ?? "");
            if (alarm?.Invoke() == true) label.Foreground = Theme.Red; else label.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            if (tip?.Invoke() is { Length: > 0 } hint && !Equals(button.ToolTip, hint)) button.ToolTip = hint;
        });
    }

    private void OpenNetwork(Rect area)
    {
        var menu = Panel(272);
        menu.Title(T("Kecepatan internet"));
        var status = Make.Text("", "Dim", 13);
        status.Margin = new Thickness(8, 2, 8, 6);
        menu.Items.Add(status);
        void Read()
        {
            _app.Stats.WantDetails();
            var speed = _app.Stats.Network;
            status.Text = _app.System.Network is { Online: true } link
                ? link.Name + "\n\n↓  " + T("Unduh") + "   " + SystemStats.SpeedText(speed?.Down) +
                    "\n↑  " + T("Unggah") + "   " + SystemStats.SpeedText(speed?.Up)
                : T("Tidak tersambung");
        }
        Read();
        _app.Tick += Read;
        menu.Closed += () => _app.Tick -= Read;
        menu.Line();
        menu.Item("\uE713", T("Pengaturan Windows"), () => Shell.Open("ms-settings:network"));
        menu.OpenBeside(area, _above);
    }

    private void AddVolume()
    {
        Button button = null!;
        var glyph = Make.Glyph("\uE995", 15);
        button = Put(BarItem.Volume, glyph, area =>
        {
            var menu = Panel(320);
            menu.Title(T("Volume"));
            var slider = new Slider { Minimum = 0, Maximum = 100, Value = (_app.System.Audio.Volume ?? 0) * 100, Margin = new Thickness(8, 2, 8, 8) };
            slider.SetResourceReference(StyleProperty, "NotchSlider");
            AutomationProperties.SetName(slider, T("Volume"));
            slider.ValueChanged += (_, e) => { _app.System.SetVolume((float)e.NewValue / 100); Refresh(); };
            menu.Items.Add(slider);
            menu.Item(_app.System.Audio.Muted ? "\uE995" : "\uE74F", _app.System.Audio.Muted ? T("Bunyikan") : T("Senyapkan"), () => _app.System.SetMuted(!_app.System.Audio.Muted));
            menu.Line();
            menu.Title(T("Pilih perangkat suara"));
            var devices = new StackPanel();
            menu.Items.Add(new ScrollViewer { Content = devices, MaxHeight = 204, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            var notice = Make.Text("…", "Dim", 12);
            notice.Margin = new Thickness(8, 4, 8, 4);
            notice.TextWrapping = TextWrapping.Wrap;
            menu.Items.Add(notice);
            menu.Line();
            menu.Item("\uE713", T("Pengaturan Windows"), () => Shell.Open("ms-settings:sound"));
            menu.OpenBeside(area, _above);
            _ = ListOutputs(menu, devices, notice);
        }, "ms-settings:sound");
        // Roda mouse langsung mengubah volume, seperti di taskbar.
        button.MouseWheel += (_, e) => { e.Handled = true; _app.System.SetVolume(Math.Clamp((_app.System.Audio.Volume ?? 0) + (e.Delta > 0 ? 0.02f : -0.02f), 0, 1)); Refresh(); };
        _updates.Add(() =>
        {
            var audio = _app.System.Audio;
            Text(glyph, audio.Muted ? "\uE74F" : HudService.VolumeIcon(audio.Volume ?? 0));
            string tip = audio.Volume is { } v ? T("Volume {0}%", Math.Round(v * 100)) : T("Tidak ada perangkat suara");
            if (!Equals(button.ToolTip, tip)) button.ToolTip = tip;
        });
    }

    private async Task ListOutputs(Flyout menu, StackPanel devices, TextBlock notice)
    {
        var (outputs, current) = SoundList.Sample?.Invoke() ?? await Task.Run(AudioLinks.Outputs);
        if (!menu.IsOpen && SoundList.Sample is null) return;
        notice.Text = T("Tidak ada perangkat suara");
        Make.Show(notice, outputs.Length == 0);
        foreach (var device in outputs)
        {
            var row = menu.Item(device.IsHeadset ? "\uE7F6" : "\uE7F5", device.Name, async () =>
            {
                devices.IsEnabled = false;
                if (SoundList.Sample is not null || device.Id == current || await Task.Run(() => AudioLinks.Use(device.Id)))
                {
                    menu.Close();
                    Refresh();
                    return;
                }
                devices.IsEnabled = true;
                notice.Text = T("Windows menolak mengubah {0}", T("Suara"));
                Make.Show(notice, true);
            }, keep: true);
            menu.Items.Remove(row);
            devices.Children.Add(row);
            row.ToolTip = device.Name;
            if (device.Id != current) continue;
            row.SetResourceReference(BackgroundProperty, "Soft");
            menu.Hint(row, "✓");
            AutomationProperties.SetHelpText(row, T("Aktif"));
        }
    }

    private void OpenBattery(Rect area)
    {
        var power = _app.Stats.Power;
        if (power.Percent is not { } percent) return;
        var menu = Panel(286);
        menu.Title(T("Baterai {0}%", percent));
        var meter = new Border { Height = 7, Margin = new Thickness(8, 1, 8, 10), CornerRadius = new CornerRadius(4), Background = Theme.Track };
        var fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4),
            Background = percent <= 20 && !power.PluggedIn ? Theme.Red : Theme.Accent };
        meter.Child = fill;
        meter.SizeChanged += (_, _) => fill.Width = meter.ActualWidth * percent / 100.0;
        AutomationProperties.SetName(meter, T("Baterai"));
        menu.Items.Add(meter);
        menu.Note((power.PluggedIn ? T("Terhubung listrik") : T("Memakai baterai")) + "   ·   " +
            (power.BatterySaver ? T("Hemat daya aktif") : T("Hemat daya mati")));
        if (!power.PluggedIn && power.Remaining is { } remaining)
            menu.Note(T("Perkiraan sisa waktu {0}", $"{(int)remaining.TotalHours} {T("jam")} {remaining.Minutes} {T("mnt")}"));
        menu.Line();
        menu.Item("\uE713", T("Daya") + "  ·  " + T("Pengaturan Windows"), () => Shell.Open("ms-settings:powersleep"));
        menu.OpenBeside(area, _above);
    }

    private void AddBattery()
    {
        var glyph = Make.Glyph("\uE83F", 17);
        var label = Label(12.5);
        label.Margin = new Thickness(5, 0, 0, 0);
        var button = Put(BarItem.Battery, Line(glyph, label), OpenBattery, "ms-settings:batterysaver");
        _updates.Add(() =>
        {
            var power = _app.Stats.Power;
            Make.Show(button, power.Percent is not null);
            if (power.Percent is not { } percent) return;
            int step = (int)Math.Round(percent / 10.0);
            Text(glyph, power.PluggedIn ? step switch { 9 => "\uE83E", 10 => "\uEA93", _ => ((char)(0xE85A + step)).ToString() } : step == 10 ? "\uE83F" : ((char)(0xE850 + step)).ToString());
            if (percent <= 20 && !power.PluggedIn) glyph.Foreground = Theme.Red; else glyph.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            Make.Show(label, _app.Settings.Current.BarBatteryPercent);
            Text(label, percent + "%");
            string tip = T("Baterai {0}%", percent) + (power.PluggedIn ? "  ·  " + T("Terhubung listrik") : "");
            if (!Equals(button.ToolTip, tip)) button.ToolTip = tip;
        });
    }

    private void AddLanguage()
    {
        var label = Label(12.5);
        label.FontWeight = FontWeights.SemiBold;
        var button = Put(BarItem.Language, label, area =>
        {
            nint window = _host.Running.Active;
            var now = InputLanguages.Current(window);
            var menu = Panel(260);
            menu.Title(T("Bahasa input"));
            foreach (var language in InputLanguages.All()) menu.Item(language.Layout == now?.Layout ? "\uE73E" : "", language.Name, () => InputLanguages.Use(window, language.Layout));
            menu.OpenBeside(area, _above);
        }, "ms-settings:regionlanguage");
        button.ToolTip = NameOf(BarItem.Language);
        string last = "";
        _updates.Add(() =>
        {
            // Dengan satu bahasa saja tidak ada yang perlu ditunjukkan.
            bool several = InputLanguages.Count > 1;
            Make.Show(button, several);
            if (!several) return;
            if (InputLanguages.Current(_host.Running.Active) is { } now) last = now.Short;
            Text(label, last.Length > 0 ? last : InputLanguages.All()[0].Short);
        });
    }

    private void AddWeather()
    {
        var icon = new WeatherIcon { Width = 17, Height = 17 };
        var label = Label(12.5);
        label.Margin = new Thickness(5, 0, 0, 0);
        var button = Put(BarItem.Weather, Line(icon, label), area => OpenPanel(NotchPage.Weather, area));
        _updates.Add(() =>
        {
            _app.Weather.Ensure();
            var report = _app.Weather.Report;
            Make.Show(button, report is not null);
            if (report is null) return;
            icon.Set(report.Sky, report.IsDay);
            Text(label, $"{Math.Round(report.Temperature)}°");
        });
    }

    private void AddClock()
    {
        var label = Label();
        label.FontWeight = FontWeights.SemiBold;
        System.Windows.Documents.Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
        var button = Put(BarItem.Clock, label, area => OpenPanel(NotchPage.Calendar, area), "ms-settings:dateandtime");
        _updates.Add(() =>
        {
            var (now, s) = (DateTime.Now, _app.Settings.Current);
            string time = L.Clock(now, s.BarSeconds);
            Text(label, s.BarDate ? L.Capital(L.Date(now, "ddd d MMM")) + "  " + time : time);
            string tip = now.ToString("D", L.Culture);
            if (!Equals(button.ToolTip, tip)) button.ToolTip = tip;
        });
    }

    // ---- Nama aplikasi aktif dan menunya ----

    private void AddApp()
    {
        var name = Label();
        (name.FontWeight, name.MaxWidth, name.TextTrimming) = (FontWeights.SemiBold, 200, TextTrimming.CharacterEllipsis);
        var button = Put(BarItem.AppName, name, area => WindowMenu(area));
        var menus = new StackPanel { Orientation = Orientation.Horizontal };
        Children.Add(menus);
        (nint Window, string Look) shown = (-1, "");
        _updates.Add(() =>
        {
            nint active = _host.Running.Active;
            string title = active == 0 ? T("Desktop") : _host.Running.Of(active)?.App.Name ?? "";
            Text(name, title);
            Make.Show(button, title.Length > 0);
            var top = active == 0 ? [] : AppMenus.Top(active).Where(m => m.Submenu != 0 && !m.IsSeparator).Take(9).ToArray();
            string look = string.Join('|', top.Select(m => m.Text + m.Submenu)); // satu jendela bisa mengganti seluruh menunya
            if (shown == (active, look)) return;
            shown = (active, look);
            menus.Children.Clear();
            for (int i = 0; i < top.Length; i++) menus.Children.Add(MenuButton(active, top[i], i));
            Resized?.Invoke();
        });
    }

    private Button MenuButton(nint window, MenuEntry entry, int position)
    {
        var label = Label();
        label.Text = entry.Text;
        var button = new Button { Content = label, Height = _height - 4, Padding = new Thickness(7, 0, 7, 0), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        button.SetResourceReference(StyleProperty, "BarButton");
        AutomationProperties.SetName(button, entry.Text);
        button.Click += (_, e) =>
        {
            e.Handled = true;
            var menu = Panel(280);
            Fill(menu, window, entry, position);
            menu.OpenBeside(AreaOf(button), _above);
        };
        return button;
    }

    private void Fill(Flyout menu, nint window, MenuEntry parent, int position)
    {
        menu.Items.Clear();
        menu.Title(parent.Text);
        foreach (var (entry, i) in AppMenus.Open(window, parent.Submenu, position).Select((e, i) => (e, i)))
        {
            if (entry.IsSeparator) { menu.Line(); continue; }
            var row = entry.Submenu != 0 ? menu.Item("\uE76C", entry.Text, () => Fill(menu, window, entry, i), true)
                : menu.Item(entry.IsChecked ? "\uE73E" : "", entry.Text, () => { AppWindows.Activate(window); _app.Obeyed(AppMenus.Run(window, entry.Command)); });
            row.IsEnabled = entry.IsEnabled;
            if (entry.Shortcut.Length > 0) menu.Hint(row, entry.Shortcut);
        }
    }

    private void WindowMenu(Rect area)
    {
        nint active = _host.Running.Active;
        var menu = Panel(264);
        if (active == 0 || _host.Running.Of(active) is not { } running)
        {
            menu.Title(T("Desktop"));
            menu.Item("\uE8FC", T("Tampilkan desktop"), ShellPlaces.ToggleDesktop);
            menu.Item("\uE8B7", T("Buka File Explorer"), () => Shell.Open("explorer.exe"));
            menu.OpenBeside(area, _above);
            return;
        }
        menu.Title(running.App.Name);
        menu.Item("\uE78B", T("Jendela baru"), () => Shell.Open(running.App.Target));
        menu.Line();
        bool maximized = AppWindows.IsMaximized(active);
        menu.Item("\uE921", T("Perkecil"), () => AppWindows.Minimize(active));
        menu.Item(maximized ? "\uE923" : "\uE922", maximized ? T("Kembalikan ukuran") : T("Maksimalkan"), () => AppWindows.Maximize(active));
        menu.Item("\uE90C", T("Setengah kiri"), () => Task.Run(() => AppWindows.Snap(active, true)));
        menu.Item("\uE90D", T("Setengah kanan"), () => Task.Run(() => AppWindows.Snap(active, false)));
        bool above = AppWindows.IsTopmost(active);
        menu.Item(above ? "\uE77A" : "\uE718", above ? T("Berhenti selalu di atas") : T("Selalu di atas"), () => AppWindows.SetTopmost(active, !above));
        if (running.Windows.Length > 1)
        {
            menu.Line();
            foreach (var w in running.Windows.Take(8)) menu.Item(w.Handle == active ? "\uE73E" : "", w.Title, () => AppWindows.Activate(w.Handle));
        }
        menu.Line();
        menu.Item("\uE8BB", T("Tutup jendela"), () => _app.Obeyed(AppWindows.Close(active)));
        menu.OpenBeside(area, _above);
    }
}

/// <summary>Tempat panel Pusat Kontrol turun: di layar yang sama dengan barnya, tepat di bawahnya.</summary>
/// <param name="Window">Dibuat saat pertama kali diperlukan, begitu juga <paramref name="Finder"/>, panel pencariannya.</param>
/// <param name="Top">Tinggi barnya.</param>
/// <param name="Close">Menutup panel yang sedang terbuka, kecuali yang disebut.</param>
public sealed record ShadeAnchor(Func<ShadeWindow> Window, Func<ShadeWindow> Finder, Func<MonitorBounds> Monitor, Func<double> Top, Action<ShadeWindow?> Close);

public static class BarText
{
    public static string Name(BarItem item) => item switch
    {
        BarItem.Logo => "Menu Mulai", BarItem.AppName => "Nama dan menu aplikasi", BarItem.Search => "Cari", BarItem.Assistant => "Tanya AI", BarItem.Weather => "Cuaca", BarItem.Cpu => "CPU", BarItem.Ram => "RAM",
        BarItem.Network => "Kecepatan internet", BarItem.Tray => "Ikon tersembunyi", BarItem.Language => "Bahasa input", BarItem.Bluetooth => "Bluetooth", BarItem.Wifi => "Wi-Fi", BarItem.Volume => "Volume",
        BarItem.Battery => "Baterai", BarItem.Notifications => "Notifikasi", BarItem.Control => "Pusat Kontrol", BarItem.Temperature => "Suhu", BarItem.Gpu => "GPU", BarItem.Fan => "Kipas", _ => "Jam",
    };
}
