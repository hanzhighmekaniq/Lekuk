using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>
/// Panel di bawah angka CPU, RAM, GPU, suhu, dan kipas. Susunannya sama: angka, satu menit terakhir, lalu aplikasi penyebabnya.
/// Isinya berbeda, sesuai yang ingin diketahui saat angka itu diklik.
/// </summary>
internal sealed class LoadPanel
{
    public const double Width = 316;
    private const int Rows = 5, HeatRows = 3;
    private const double RowHeight = 34;
    private static readonly TimeSpan First = TimeSpan.FromMilliseconds(700), Every = TimeSpan.FromSeconds(1.5);

    /// <summary>Isi contoh untuk pemeriksa tampilan; daftar prosesnya tidak dibaca.</summary>
    internal static (AppUse[] Apps, double[] Cores, List<AppWindow> Open)? Sample { get; set; }

    /// <summary>Berapa kali prosesnya sudah dibaca, untuk memastikan pembacaannya berhenti saat panelnya ditutup.</summary>
    internal static int Reads { get; private set; }

    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly Flyout _menu;
    private readonly AppRank _rank;
    private readonly List<Action> _updates = [];
    private readonly List<AppRow> _rows = [];
    private readonly StackPanel _list = new() { Background = Brushes.Transparent };
    private readonly TextBlock _empty = Make.Text("…", "Dim", 13);
    private CoreBars? _cores;

    private SystemStats Stats => _app.Stats;

    /// <param name="all">Membuka halaman Sistem.</param>
    public static void Open(AppServices app, DockHost host, Flyout menu, BarItem item, Rect area, bool above, Action all)
    {
        var panel = new LoadPanel(app, host, menu, item);
        menu.Line();
        menu.Item("\uE9D9", T("Lihat semua"), all);
        panel.Start();
        menu.OpenBeside(area, above);
    }

    private LoadPanel(AppServices app, DockHost host, Flyout menu, BarItem item)
    {
        (_app, _host, _menu) = (app, host, menu);
        _rank = item switch { BarItem.Cpu => AppRank.Cpu, BarItem.Ram => AppRank.Memory, BarItem.Gpu => AppRank.Gpu, _ => AppRank.Heat };
        menu.Title(T(BarText.Name(item)));
        switch (item)
        {
            case BarItem.Cpu:
                Tiles(
                    (T("Beban"), false, () => (Percent(Stats.Cpu), "", Heat.Normal)),
                    (T("Kecepatan"), false, () => (Stats.Hardware.CpuGHz is { } speed ? Number(speed, "0.0") + " GHz" : null, "", Heat.Normal)),
                    (T("Suhu"), false, () => Degrees(Stats.Hardware.Temperature)));
                Graph("", 0, 100, v => Percent((int)v)!, Stats.CpuPast);
                Heading("Beban tiap inti");
                _cores = new CoreBars { Margin = new Thickness(8, 0, 8, 6) };
                AutomationProperties.SetName(_cores, T("Beban tiap inti"));
                menu.Items.Add(_cores);
                Apps("Paling banyak memakai CPU");
                break;
            case BarItem.Ram:
                Tiles(
                    (T("Terpakai"), false, () => (Percent(Stats.Memory?.Percent), Stats.Memory is { } m ? T("{0} dari {1} GB", Number(m.UsedGB, "0.0"), Number(m.TotalGB, "0")) : "", Heat.Normal)),
                    (T("Sisa"), false, () => (Stats.Memory is { } m ? $"{Number(m.TotalGB - m.UsedGB, "0.0")} {T("GB")}" : null, "", Heat.Normal)));
                Graph("", 0, 100, v => Percent((int)v)!, Stats.MemoryPast);
                Apps("Paling banyak memakai RAM");
                break;
            case BarItem.Gpu:
                var cards = Stats.Hardware.Gpus.Take(SystemStats.MostGpus).ToArray();
                Tiles([.. cards.Select((card, i) => (card.ShortName, cards.Length > 1, (Func<(string?, string, Heat)>)(() =>
                {
                    var now = Stats.Hardware.Gpus.ElementAtOrDefault(i);
                    string note = string.Join("  ·  ", new[] { SystemStats.Degrees(now?.Temperature), now?.MemoryGB is { } used ? $"{Number(used, "0.0")} {T("GB")}" : null }.OfType<string>());
                    return (Percent(now?.Load), note, now?.Temperature is { } t ? HardwareState.HeatOf(t) : Heat.Normal);
                })))]);
                Graph("", 0, 100, v => Percent((int)v)!, Stats.GpuPast[..Math.Max(1, cards.Length)]);
                Apps("Paling banyak memakai GPU");
                break;
            case BarItem.Temperature:
                bool both = Stats.Hardware.Main?.Temperature is not null;
                Tiles([("CPU", both, () => Degrees(Stats.Hardware.Temperature)), .. both ? [("GPU", true, () => Degrees(Stats.Hardware.Main?.Temperature))] : Array.Empty<(string, bool, Func<(string?, string, Heat)>)>()]);
                Graph("", 30, 100, v => $"{v}°", both ? [Stats.TemperaturePast, Stats.GpuTemperaturePast] : [Stats.TemperaturePast]);
                var peak = Make.Text("", "Dim", 12.5);
                (peak.Margin, peak.TextWrapping) = (new Thickness(8, 0, 8, 6), TextWrapping.Wrap);
                menu.Items.Add(peak);
                _updates.Add(() => peak.Text = T("Tertinggi sejak HanzDeck dibuka: {0}", string.Join("  ·  ", new[] { Stats.Hottest is { } c ? $"CPU {c}°" : null, both && Stats.HottestGpu is { } g ? $"GPU {g}°" : null }.OfType<string>())));
                Apps("Kemungkinan penyebabnya");
                break;
            default:
                int fans = Math.Clamp(Stats.Hardware.Fans.Length, 1, SystemStats.MostFans);
                Tiles([.. Enumerable.Range(0, fans).Select(i => (fans > 1 ? $"{T("Kipas")} {i + 1}" : T("Kipas"), fans > 1, (Func<(string?, string, Heat)>)(() =>
                    (i < Stats.Hardware.Fans.Length ? Stats.Hardware.Fans[i].ToString("N0", L.Culture) : null, "RPM", Heat.Normal))))]);
                // Dua grafik dengan waktu yang sejajar, bukan satu grafik dengan dua skala, supaya hubungan keduanya tidak menipu mata.
                Graph("RPM", 0, 5000, v => v.ToString("N0", L.Culture), Stats.FanPast[..fans]);
                if (Stats.Hardware.Temperature is not null) Graph(T("Suhu"), 30, 100, v => $"{v}°", Stats.TemperaturePast);
                Apps("Kemungkinan penyebabnya");
                break;
        }
    }

    private static string? Percent(int? value) => value is { } v ? v + "%" : null;
    private static string Number(double value, string format) => value.ToString(format, L.Culture);

    private static (string?, string, Heat) Degrees(int? value)
    {
        if (value is not { } t) return (null, "", Heat.Normal);
        var heat = HardwareState.HeatOf(t);
        return ($"{t}°", heat switch { Heat.Hot => T("Panas"), Heat.Warm => T("Hangat"), _ => T("Normal") }, heat);
    }

    /// <summary>Angka utama berdampingan. Yang bertanda punya warna yang sama dengan garisnya di grafik.</summary>
    private void Tiles(params (string Label, bool Marked, Func<(string? Value, string Note, Heat Heat)> Read)[] tiles)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Clamp(tiles.Length, 1, tiles.Length == 4 ? 2 : 3), Margin = new Thickness(8, 0, 8, 6) };
        for (int i = 0; i < tiles.Length; i++)
        {
            var (label, marked, read) = tiles[i];
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            if (marked)
            {
                var key = new Border { Width = 10, Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                key.SetResourceReference(Border.BackgroundProperty, i == 0 ? "Accent" : "FgDim");
                head.Children.Add(key);
            }
            head.Children.Add(Make.Text(label, "Dim", 12.5));
            var value = Make.Text("", null, 23);
            value.FontWeight = FontWeights.SemiBold;
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            var note = Make.Text("", "Dim", 12);
            var tile = new StackPanel { Margin = new Thickness(0, 0, 6, 0), Children = { head, value, note } };
            grid.Children.Add(tile);
            _updates.Add(() =>
            {
                var (now, detail, heat) = read();
                (value.Text, note.Text) = (now ?? "–", detail);
                note.Show(detail.Length > 0);
                if (heat == Heat.Normal) note.Tint("FgDim"); else note.Foreground = heat == Heat.Hot ? Theme.Red : Theme.Orange;
                AutomationProperties.SetName(tile, $"{label} {value.Text} {detail}");
            });
        }
        _menu.Items.Add(grid);
    }

    private void Graph(string name, double low, double high, Func<double, string> text, params LoadHistory[] series)
    {
        var graph = new LineGraph(low, high, series) { Margin = new Thickness(8, 2, 8, 0) };
        var (left, right) = (Make.Text("", "Dim", 11.5), Make.Text("", "Dim", 11.5));
        DockPanel.SetDock(right, Dock.Right);
        left.TextTrimming = TextTrimming.CharacterEllipsis;
        var caption = new DockPanel { Margin = new Thickness(8, 3, 8, 7), Children = { right, left } };
        _menu.Items.Add(graph);
        _menu.Items.Add(caption);
        void Say()
        {
            string prefix = name.Length > 0 ? name + "  ·  " : "";
            left.Text = prefix + (graph.Pointed is { } at ? at == LoadHistory.Seconds ? T("Sekarang") : T("{0} detik lalu", LoadHistory.Seconds - at) : T("1 menit terakhir"));
            right.Text = graph.Pointed is { } i ? string.Join("  ·  ", series.Select(s => s.Values[i] is { } v ? text(v) : "–")) : $"{text(low)} – {text(graph.High)}";
            right.Tint(graph.Pointed is null ? "FgDim" : "Fg");
            AutomationProperties.SetName(graph, $"{prefix}{T("1 menit terakhir")}");
        }
        graph.PointedChanged += Say;
        _updates.Add(() => { graph.Refresh(); Say(); });
    }

    private void Heading(string text)
    {
        var heading = Make.Text(T(text), "Dim", 12.5);
        (heading.FontWeight, heading.Margin) = (FontWeights.SemiBold, new Thickness(8, 4, 8, 5));
        _menu.Items.Add(heading);
    }

    private void Apps(string title)
    {
        Heading(title);
        int count = _rank == AppRank.Heat ? HeatRows : Rows;
        for (int i = 0; i < count; i++)
        {
            var row = new AppRow(this);
            _rows.Add(row);
            _list.Children.Add(row.View);
        }
        (_empty.Margin, _empty.VerticalAlignment, _empty.TextWrapping) = (new Thickness(8, 4, 8, 0), VerticalAlignment.Top, TextWrapping.Wrap);
        // Tingginya tetap, supaya panelnya tidak naik turun saat daftarnya berubah.
        _menu.Items.Add(new Grid { Height = count * RowHeight, Children = { _empty, _list } });
    }

    private void Start()
    {
        Refresh();
        _app.Tick += Refresh;
        _menu.Closed += () => _app.Tick -= Refresh;
        if (Sample is { } sample) { Show(sample.Apps, sample.Cores, sample.Open); _app.Tick -= Refresh; }
        else _menu.Card.Dispatcher.BeginInvoke(WatchAsync, DispatcherPriority.Background);
    }

    private void Refresh()
    {
        Stats.WantSensors();
        foreach (var update in _updates) update();
    }

    /// <summary>Membaca proses di latar belakang, hanya selama panelnya terbuka.</summary>
    private async void WatchAsync()
    {
        using var load = new ProcessLoad();
        var windows = new AppWindows();
        bool gpu = _rank is AppRank.Gpu or AppRank.Heat, first = true;
        while (_menu.IsOpen)
        {
            var (apps, cores, open) = await Task.Run(() => (AppUse.Group(load.Read(gpu)), load.Cores(), windows.Read().Where(w => !IsCopying(w.Handle)).ToList()));
            Reads++;
            if (!_menu.IsOpen) return;
            // Beban dihitung dari selisih dua bacaan; memorinya sudah benar sejak bacaan pertama.
            if (!first || _rank == AppRank.Memory) Show(apps, cores, open);
            await Task.Delay(first ? First : Every);
            first = false;
        }
    }

    /// <summary>Jendela kemajuan salin atau pindah berkas juga milik File Explorer; menutupnya membatalkan pekerjaannya.</summary>
    private static bool IsCopying(nint window) => ForegroundWatch.ClassOf(window) == "OperationStatusWindow";

    private void Show(AppUse[] apps, double[] cores, List<AppWindow> open)
    {
        _cores?.Set(cores);
        var shown = AppUse.Arrange([.. _rows.Select(r => r.Key).Where(k => k.Length > 0)], apps, _rank, _rows.Count, _list.IsMouseOver || _list.IsKeyboardFocusWithin);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (i >= shown.Length) _rows[i].Clear();
            else if (shown[i] is { } app) _rows[i].Set(app, [.. open.Where(w => w.Path.Length > 0 && w.Path.Equals(app.Path, StringComparison.OrdinalIgnoreCase))]);
            else _rows[i].Gone();
        }
        _empty.Text = T("Tidak ada aplikasi yang memberatkan saat ini.");
        _empty.Show(shown.Length == 0);
    }

    private string Value(AppUse app) => _rank switch
    {
        AppRank.Memory => app.Memory >= 1e9 ? $"{Number(app.Memory / 1073741824.0, "0.0")} {T("GB")}" : $"{Number(app.Memory / 1048576.0, "0")} {T("MB")}",
        AppRank.Heat => string.Join("  ·  ", new[] { app.Cpu >= 0.5 ? "CPU " + Share(app.Cpu) : null, app.Gpu >= 0.5 ? "GPU " + Share(app.Gpu) : null }.OfType<string>()),
        AppRank.Gpu => Share(app.Gpu),
        _ => Share(app.Cpu),
    };

    private static string Share(double percent) => Number(percent, percent < 9.95 ? "0.0" : "0") + "%";

    /// <summary>Satu aplikasi. Tombol tutupnya hanya ada bila aplikasinya punya jendela, dan harus diklik dua kali.</summary>
    private sealed class AppRow
    {
        private readonly LoadPanel _panel;
        private readonly Image _icon = new() { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _glyph = Make.Glyph("\uE770", 14), _name = Make.Text("", null, 13), _value = Make.Text("", "Dim", 12.5);
        private readonly Button _close, _sure;
        private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromSeconds(3) };
        private AppWindow[] _windows = [];
        private long _asked;

        public AppRow(LoadPanel panel)
        {
            _panel = panel;
            _close = Make.IconButton("\uE711", "", () => Ask(true), true);
            _sure = Make.Button(T("Tutup?"), Close);
            (_sure.Padding, _sure.FontSize, _sure.Foreground, _sure.VerticalAlignment) = (new Thickness(8, 3, 8, 3), 12, Theme.Red, VerticalAlignment.Center);
            Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            _name.Margin = new Thickness(10, 0, 8, 0);
            // Tempat tombolnya selalu ada, jadi angkanya tetap sebaris.
            var end = new Grid { MinWidth = 26, Margin = new Thickness(6, 0, 0, 0), Children = { _close, _sure } };
            DockPanel.SetDock(end, Dock.Right);
            DockPanel.SetDock(_value, Dock.Right);
            var picture = new Grid { Width = 18, Children = { _glyph, _icon } };
            View = new DockPanel { Height = RowHeight, Margin = new Thickness(8, 0, 2, 0), Background = Brushes.Transparent, Children = { end, _value, picture, _name } };
            _wait.Tick += (_, _) => Ask(false);
            panel._menu.Closed += _wait.Stop;
            Clear();
        }

        public DockPanel View { get; }
        public string Key { get; private set; } = "";

        public void Clear()
        {
            (Key, _windows) = ("", []);
            Ask(false);
            View.Visibility = Visibility.Hidden;
        }

        /// <summary>Aplikasinya baru saja ditutup; barisnya tetap di tempat sampai mouse pergi.</summary>
        public void Gone()
        {
            _windows = [];
            _value.Text = "–";
            Ask(false);
        }

        public void Set(AppUse app, AppWindow[] windows)
        {
            if (Key != app.Key)
            {
                Key = app.Key;
                Ask(false);
                Name(app.Name);
                _icon.Source = null;
                _glyph.Show(true);
                if (app.Path.Length > 0) Identify(app);
            }
            _windows = app.Path.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ? [] : windows;
            _value.Text = _panel.Value(app);
            View.Visibility = Visibility.Visible;
            Buttons();
        }

        private async void Identify(AppUse app)
        {
            var known = _panel._host.Running.Match.Find("", app.Path);
            if (known.Target != app.Path) Name(known.Name);
            else if (await Task.Run(() => ProcessLoad.Describe(app.Path)) is { Length: > 0 } described && Key == app.Key) Name(described);
            if (await IconLoader.GetAsync(app.Path, 36, true) is not { } icon || Key != app.Key) return;
            _icon.Source = icon;
            _glyph.Show(false);
        }

        private void Name(string name)
        {
            (_name.Text, _name.ToolTip) = (name, name);
            string label = T("Tutup {0}", name);
            _close.ToolTip = label;
            AutomationProperties.SetName(_close, label);
            AutomationProperties.SetName(_sure, label);
        }

        private void Ask(bool sure)
        {
            _wait.Stop();
            _asked = sure ? Environment.TickCount64 : 0;
            if (sure) _wait.Start();
            Buttons();
        }

        private void Buttons()
        {
            _sure.Show(_asked > 0 && _windows.Length > 0);
            _close.Visibility = _asked == 0 && _windows.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        }

        private void Close()
        {
            if (Environment.TickCount64 - _asked < PowerMenu.Settle.TotalMilliseconds) return; // klik kedua dari klik ganda
            Ask(false);
            _panel._app.CloseWindows(_windows);
        }
    }
}
