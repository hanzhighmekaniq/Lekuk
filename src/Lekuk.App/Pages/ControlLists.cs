using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Lekuk.App.Ui;
using Lekuk.Core.Control;
using Lekuk.Windows;

namespace Lekuk.App.Pages;

/// <summary>Daftar pilihan di dalam Pusat Kontrol, misalnya jaringan Wi-Fi, supaya tidak perlu membuka Pengaturan Windows.</summary>
public abstract class ControlList : DockPanel
{
    private const double RowHeight = 44, Head = 44;
    private readonly TextBlock _busy = Make.Text("", "Dim", 12), _note = Make.Text("", "Dim", 12.5);
    private readonly Button _help;
    private Action _helped = () => { };

    protected ControlList(AppServices app, string title, string settings, int rows, Action back)
    {
        (App, Tall) = (app, Head + rows * RowHeight);
        var head = new DockPanel { Height = Head - 4, Margin = new Thickness(0, 0, 8, 4) };
        var home = Make.IconButton("\uE72B", T("Kembali"), back);
        Direction.Turn(home);
        home.Margin = new Thickness(-8, 0, 4, 0);
        var more = Make.IconButton("\uE713", T("Pengaturan {0}", title), () => Shell.Open(settings));
        SetDock(more, Dock.Right);
        SetDock(_busy, Dock.Right);
        _busy.Margin = new Thickness(8, 0, 6, 0);
        foreach (var part in new FrameworkElement[] { home, more, _busy, Make.Text(title, "Strong") }) head.Children.Add(part);
        SetDock(head, Dock.Top);
        Children.Add(head);

        (_note.TextWrapping, _note.Margin) = (TextWrapping.Wrap, new Thickness(4, 6, 12, 10));
        _help = Make.Button("", () => _helped());
        (_help.HorizontalAlignment, _help.Margin) = (HorizontalAlignment.Left, new Thickness(4, 0, 0, 0));
        Children.Add(new ScrollViewer { Content = new StackPanel { Children = { Rows, _note, _help }, Margin = new Thickness(0, 0, 8, 0) }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Say("");
    }

    protected AppServices App { get; }
    protected StackPanel Rows { get; } = new();
    /// <summary>Tinggi tetap, supaya panelnya tidak naik turun selagi isinya berdatangan.</summary>
    public double Tall { get; }

    public virtual void Start() { }
    public virtual void Stop() { }
    /// <summary>Dipanggil setiap detik selama tampil.</summary>
    public virtual void Tick() { }

    protected void Busy(string text) { if (_busy.Text != text) _busy.Text = text; }

    /// <summary>Keterangan di bawah daftar, dengan tombol bila ada yang bisa dilakukan.</summary>
    protected void Say(string text, string label = "", Action? help = null)
    {
        _note.Text = text;
        _note.Show(text.Length > 0);
        _help.Content = label;
        _help.Show(help is not null);
        _helped = help ?? (() => { });
    }

    protected static Button Line(string icon, string title, string detail, Action click, bool on = false, string side = "")
    {
        var glyph = Make.Glyph(icon, 17);
        (glyph.Width, glyph.Margin) = (24, new Thickness(4, 0, 12, 0));
        if (on) glyph.Tint("AccentText");
        var name = new TextBlock { Text = title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis }.Own();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (detail.Length > 0) text.Children.Add(Make.Text(detail, "Dim", 12));
        var line = new DockPanel();
        line.Children.Add(glyph);
        if (side.Length > 0) { var mark = Make.Glyph(side, 13); SetDock(mark, Dock.Right); mark.Margin = new Thickness(8, 0, 4, 0); line.Children.Add(mark); }
        line.Children.Add(text);
        var row = Make.Clickable(line, click, "RowButton");
        (row.Height, row.Padding) = (RowHeight, new Thickness(6, 0, 6, 0));
        if (on) row.SetResourceReference(BackgroundProperty, "Soft");
        AutomationProperties.SetName(row, detail.Length > 0 ? $"{title}, {detail}" : title);
        return row;
    }
}

/// <summary>Mencari dan menyambungkan Wi-Fi.</summary>
public sealed class WifiList : ControlList
{
    private readonly Action<Control> _focus;
    private WifiNetwork[] _networks = [];
    private WifiAccess _access = WifiAccess.Ready;
    private string _open = "", _joining = "", _look = "", _problem = "";
    private bool _ask, _reading, _shown;
    private int _ticks;

    /// <param name="focus">Memberi fokus ke kolom kata sandi.</param>
    public WifiList(AppServices app, Action back, Action<Control> focus) : base(app, "Wi-Fi", "ms-settings:network-wifi", 7, back) => _focus = focus;

    /// <summary>Isi contoh untuk pemeriksa tampilan; null berarti jaringan sebenarnya.</summary>
    internal static Func<(WifiAccess, WifiNetwork[])>? Sample { get; set; }

    public override void Start()
    {
        _shown = true;
        _ticks = 0;
        Tick();
    }

    public override void Stop() => _shown = false;

    public override async void Tick()
    {
        if (!_shown || _reading) return;
        if (App.System.Radios.Wifi == false) { Draw(); _ticks = 0; return; }
        // Pencarian baru tiap sepuluh detik; hasilnya dibaca tiap dua detik.
        bool scan = _ticks % 10 == 0 && Sample is null;
        if (_ticks++ % 2 != 0) return;
        _reading = true;
        try { (_access, _networks) = await Task.Run(() => { if (scan) WifiNetworks.Scan(); return Sample?.Invoke() ?? WifiNetworks.Read(); }); }
        finally { _reading = false; }
        if (_shown) Draw();
    }

    private void Draw(bool force = false)
    {
        bool off = App.System.Radios.Wifi == false;
        // Kekuatan sinyal dibulatkan supaya barisnya tidak terus bertukar tempat.
        var list = off ? [] : _networks.OrderByDescending(n => n.IsConnected).ThenByDescending(n => n.IsKnown).ThenByDescending(n => n.Signal / 25).ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        string look = $"{off}|{_access}|{_open}|{_ask}|{_joining}|{_problem}|" + string.Join('|', list.Select(n => $"{n.Name},{Bars(n)},{n.IsConnected},{n.IsKnown},{n.Lock}"));
        Busy(off || _access != WifiAccess.Ready || _joining.Length > 0 ? "" : _ticks < 6 ? T("Mencari…") : "");
        // Kata sandi yang sedang diketik tidak boleh hilang karena daftarnya diperbarui.
        if (look == _look || !force && _open.Length > 0 && _ask && !off) return;
        _look = look;
        Rows.Children.Clear();
        foreach (var network in list)
        {
            string detail = network.Name == _joining ? T("Menyambungkan…") : network.IsConnected ? T("Tersambung") : network.IsKnown ? T("Tersimpan") : network.Lock switch { WifiLock.Open or WifiLock.Enhanced => T("Tanpa kata sandi"), WifiLock.Other => T("Jaringan kantor"), _ => T("Butuh kata sandi") };
            Rows.Children.Add(Line(Bars(network) switch { 0 => "\uE872", 1 => "\uE873", 2 => "\uE874", _ => "\uE701" }, network.Name, detail, () => Choose(network), network.IsConnected, network.Lock is WifiLock.Open or WifiLock.Enhanced ? "" : "\uE72E"));
            if (network.Name == _open) Rows.Children.Add(_ask ? Password(network) : Leave());
        }
        if (off) Say(T("Wi-Fi sedang mati."), T("Nyalakan"), async () => { await App.System.SetWifiAsync(true); _ticks = 0; Tick(); });
        else if (_access == WifiAccess.NoPermission) Say(T("Windows butuh izin lokasi untuk menampilkan jaringan Wi-Fi."), T("Buka izin lokasi"), () => Shell.Open("ms-settings:privacy-location"));
        else if (_access == WifiAccess.NoDevice) Say(T("Tidak tersedia di perangkat ini sekarang"));
        else Say(_problem.Length > 0 ? _problem : list.Count == 0 ? T("Belum ada jaringan yang ditemukan.") : "");
    }

    private static int Bars(WifiNetwork network) => Math.Min(3, network.Signal / 25);

    private void Choose(WifiNetwork network)
    {
        if (_joining.Length > 0) return;
        _problem = "";
        if (_open == network.Name) { _open = ""; Draw(true); return; }
        if (network.Lock == WifiLock.Other && !network.IsKnown) { Shell.Open("ms-settings:network-wifi"); return; } // masuknya memakai akun, bukan satu kata sandi
        if (network.IsConnected) Expand(network, false);
        else if (!network.IsKnown && WifiProfile.NeedsPassword(network.Lock)) Expand(network, true);
        else Join(network, "");
    }

    private void Expand(WifiNetwork network, bool ask)
    {
        (_open, _ask) = (network.Name, ask);
        Draw(true);
    }

    private FrameworkElement Leave()
    {
        var button = Make.Button(T("Putuskan"), async () =>
        {
            _open = "";
            await Task.Run(WifiNetworks.Disconnect);
            await App.System.RefreshAsync();
            _ticks = 0;
            Tick();
        });
        (button.HorizontalAlignment, button.Margin) = (HorizontalAlignment.Left, new Thickness(46, 2, 0, 8));
        return button;
    }

    private FrameworkElement Password(WifiNetwork network)
    {
        var box = new PasswordBox { MaxLength = 64, FontSize = 14, Padding = new Thickness(10, 6, 10, 6), VerticalContentAlignment = VerticalAlignment.Center };
        box.SetResourceReference(Control.BackgroundProperty, "Soft");
        box.SetResourceReference(Control.ForegroundProperty, "Fg");
        box.SetResourceReference(PasswordBox.CaretBrushProperty, "Fg");
        box.SetResourceReference(Control.BorderBrushProperty, "Track");
        AutomationProperties.SetName(box, T("Kata sandi untuk {0}", network.Name));
        var go = Make.Button(T("Sambungkan"), Try, true);
        go.IsEnabled = false;
        go.Margin = new Thickness(8, 0, 0, 0);
        box.PasswordChanged += (_, _) => go.IsEnabled = WifiProfile.IsPassword(box.Password);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Try(); } };
        var line = new DockPanel { Margin = new Thickness(46, 2, 0, 8) };
        SetDock(go, Dock.Right);
        line.Children.Add(go);
        line.Children.Add(box);
        line.Loaded += (_, _) => _focus(box);
        return line;

        void Try() { if (WifiProfile.IsPassword(box.Password)) Join(network, box.Password); }
    }

    private async void Join(WifiNetwork network, string password)
    {
        (_joining, _open, _problem) = (network.Name, "", "");
        Draw(true);
        bool ok = await Task.Run(() => Sample is null && WifiNetworks.Connect(network, password));
        _joining = "";
        await App.System.RefreshAsync();
        if (!ok)
        {
            bool locked = WifiProfile.NeedsPassword(network.Lock);
            _problem = locked ? T("Tidak bisa tersambung ke {0}. Periksa kata sandinya.", network.Name) : T("Tidak bisa tersambung ke {0}.", network.Name);
            if (locked) (_open, _ask) = (network.Name, true);
        }
        if (!_shown) return;
        Draw(true);
        _ticks = 0;
        Tick();
    }
}

/// <summary>Mencari, menyandingkan, dan menyambungkan perangkat Bluetooth.</summary>
public sealed class BluetoothList : ControlList
{
    private readonly BluetoothDevices _devices = new();
    private string _busy = "", _look = "", _problem = "", _pin = "";
    private TaskCompletionSource<bool>? _answer;
    private bool _shown, _asks;

    public BluetoothList(AppServices app, Action back) : base(app, "Bluetooth", "ms-settings:bluetooth", 7, back) => _devices.Changed += () => Dispatcher.BeginInvoke(() => { if (_shown) Draw(); });

    internal static Func<BluetoothItem[]>? Sample { get; set; }

    public override void Start()
    {
        _shown = true;
        if (App.System.Radios.Bluetooth != false && Sample is null) _devices.Start();
        Draw();
    }

    public override void Stop()
    {
        _shown = false;
        _answer?.TrySetResult(false);
        _devices.Stop();
    }

    public override void Tick() => Draw();

    private void Draw()
    {
        bool off = App.System.Radios.Bluetooth == false;
        var list = off ? [] : (Sample?.Invoke() ?? _devices.Items).Where(d => d.IsPaired || d.CanPair).OrderByDescending(d => d.IsConnected).ThenByDescending(d => d.IsPaired).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Busy(_devices.IsSearching ? T("Mencari…") : "");
        string look = $"{off}|{_busy}|{_problem}|{_pin}|{_devices.IsSearching}|" + string.Join('|', list.Select(d => $"{d.Id},{d.Name},{d.IsPaired},{d.IsConnected}"));
        if (look == _look) return;
        _look = look;
        Rows.Children.Clear();
        foreach (var device in list)
        {
            string detail = device.Id == _busy ? device.IsPaired ? T("Menyambungkan…") : T("Menyandingkan…") : device.IsConnected ? T("Tersambung") : device.IsPaired ? T("Tersimpan") : T("Perangkat baru");
            Rows.Children.Add(Line(device.IsAudio ? "\uE7F6" : "\uE702", device.Name, detail, () => Choose(device), device.IsConnected));
            if (device.Id == _busy && _pin.Length > 0) Rows.Children.Add(Pin());
        }
        if (off) Say(T("Bluetooth sedang mati."), T("Nyalakan"), async () => { if (await App.System.SetBluetoothAsync(true) && _shown) { await Task.Delay(600); Start(); } });
        else if (_problem.Length > 0) Say(_problem);
        else if (_devices.IsSearching || Sample is not null) Say(list.Count == 0 ? T("Belum ada perangkat yang ditemukan. Nyalakan mode penyandingannya.") : "");
        else Say(T("Perangkat baru tidak muncul? Nyalakan mode penyandingannya."), T("Cari lagi"), _devices.Start);
    }

    private StackPanel Pin()
    {
        var text = Make.Text(_asks ? T("Apakah angka ini sama di perangkatnya? {0}", _pin) : T("Ketik angka ini di perangkatnya: {0}", _pin), null, 13);
        text.TextWrapping = TextWrapping.Wrap;
        var panel = new StackPanel { Margin = new Thickness(46, 2, 8, 8), Children = { text } };
        if (!_asks) return panel;
        var yes = Make.Button(T("Sama"), () => _answer?.TrySetResult(true), true);
        var no = Make.Button(T("Tidak sama"), () => _answer?.TrySetResult(false));
        no.Margin = new Thickness(8, 0, 0, 0);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { yes, no } });
        return panel;
    }

    private Task<bool> Ask(string pin, bool confirm)
    {
        var answer = _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.BeginInvoke(() => { (_pin, _asks) = (pin, confirm); if (_shown) Draw(); else answer.TrySetResult(false); });
        return answer.Task;
    }

    private async void Choose(BluetoothItem device)
    {
        if (_busy.Length > 0 || Sample is not null) return;
        _problem = "";
        _busy = device.Id;
        // Mouse, keyboard, dan ponsel yang memulai sambungannya, bukan komputer.
        if (device.IsPaired && !device.IsAudio && (device.IsConnected || await Task.Run(() => AudioLinks.Count(device.Address)) == 0))
        {
            _busy = "";
            if (!device.IsConnected) _problem = T("Nyalakan {0}, nanti tersambung sendiri.", device.Name);
            if (_shown) Draw();
            return;
        }
        Draw();
        bool ok = device.IsPaired ? await _devices.ConnectAsync(device, !device.IsConnected) : await _devices.PairAsync(device.Id, Ask);
        (_busy, _pin, _answer) = ("", "", null);
        if (!ok) _problem = device.IsPaired ? T("Tidak bisa tersambung ke {0}. Pastikan perangkatnya menyala dan dekat.", device.Name) : T("{0} tidak bisa disandingkan. Nyalakan mode penyandingannya, lalu coba lagi.", device.Name);
        if (_shown) Draw();
    }
}

/// <summary>Memilih perangkat suara.</summary>
public sealed class SoundList(AppServices app, Action back) : ControlList(app, T("Suara"), "ms-settings:sound", 5, back)
{
    private (AudioDevice[] Devices, string Current) _now = ([], "");
    private bool _reading, _shown;
    internal static Func<(AudioDevice[], string)>? Sample { get; set; }

    public override void Start() { _shown = true; Tick(); }
    public override void Stop() => _shown = false;

    public override async void Tick()
    {
        if (!_shown || _reading) return;
        _reading = true;
        var next = Sample?.Invoke() ?? await Task.Run(AudioLinks.Outputs);
        _reading = false;
        if (!_shown || Rows.Children.Count > 0 && next.Item2 == _now.Current && next.Item1.SequenceEqual(_now.Devices)) return;
        _now = next;
        Rows.Children.Clear();
        foreach (var device in _now.Devices)
            Rows.Children.Add(Line(device.IsHeadset ? "\uE7F6" : "\uE7F5", device.Name, "", async () => { if (Sample is null && !await Task.Run(() => AudioLinks.Use(device.Id))) Say(T("Windows menolak mengubah {0}", T("Suara"))); Tick(); }, device.Id == _now.Current, device.Id == _now.Current ? "\uE73E" : ""));
        Say(_now.Devices.Length == 0 ? T("Tidak ada perangkat suara") : "");
    }
}

/// <summary>Memilih tampilan saat ada layar kedua.</summary>
public sealed class ProjectList(AppServices app, Action back) : ControlList(app, T("Proyeksi"), "ms-settings:display", 5, back)
{
    public override void Start() => Draw(null);

    private async void Draw(string? problem)
    {
        var now = await Task.Run(ProjectScreen.Read);
        Rows.Children.Clear();
        foreach (var (mode, icon, label) in new[] { (ProjectMode.ThisOnly, "\uE7F8", T("Layar komputer saja")), (ProjectMode.Duplicate, "\uE8C8", T("Gandakan")), (ProjectMode.Extend, "\uE740", T("Perluas")), (ProjectMode.SecondOnly, "\uE7F4", T("Layar kedua saja")) })
            Rows.Children.Add(Line(icon, label, "", async () => Draw(await Task.Run(() => ProjectScreen.Set(mode)) ? null : T("Layar kedua tidak ditemukan.")), now == mode, now == mode ? "\uE73E" : ""));
        Say(problem ?? "");
    }
}
