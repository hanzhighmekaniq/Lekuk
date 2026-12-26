using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Dock di satu layar. Semua gerakannya dihitung di satu tempat dan hanya berjalan selama ada yang bergerak.</summary>
public sealed class DockWindow : Window
{
    /// <summary>Aplikasi yang diseret dari Menu Mulai: nama dan alamatnya dalam dua baris.</summary>
    public const string AppFormat = "Lekuk.App";
    private const double BounceHeight = 16, DragStart = 6, DropOut = 70, SplitGap = 8, EndGap = 8;
    private static readonly TimeSpan BounceTime = TimeSpan.FromMilliseconds(460);

    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly Canvas _stage = new();
    private readonly DockPlate _plate = new();
    private readonly Rectangle _catch = new() { Fill = Almost(), RadiusX = 8, RadiusY = 8 }, _edge = new() { Fill = Almost() };
    private readonly Border _bubble = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 5, 11, 6), BorderThickness = new Thickness(1), Opacity = 0, IsHitTestVisible = false };
    private readonly TextBlock _name = new() { FontSize = 13 };
    private readonly TranslateTransform _slide = new(), _shift = new();
    private readonly StatusStrip _status;
    private readonly Border _split = new() { Width = 1, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly List<DockTile> _tiles = [];
    private AppBar? _bar;
    private nint _hwnd;
    private MonitorBounds _monitor;
    private double _dpi = 1, _size, _gap, _pad, _largest, _bottom, _height, _plateHeight;
    private DockPlace _place;
    private double _mouse, _pull, _strength, _hidden;
    private bool _inside, _hide, _full, _moving, _framing, _raised, _names;
    private readonly FramePacer _pacer = new();
    private readonly List<double> _widths = [];
    private readonly List<DockTile> _row = [];
    private DockMath.Slot[] _slots = [];
    private DockTile? _under, _pressed, _dragged, _into;
    private Point _pressAt, _dragAt;
    private int _gapAt = -1;
    private Rect _plateArea, _restArea;
    private readonly System.Windows.Threading.DispatcherTimer _leaveDelay = new() { Interval = TimeSpan.FromMilliseconds(160) };

    public DockWindow(AppServices app, DockHost host, MonitorBounds monitor)
    {
        (_app, _host, _monitor) = (app, host, monitor);
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = (T("Dock"), WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, false, false, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(FontFamilyProperty, "TextFont");
        AllowDrop = true;

        _bubble.Child = _name;
        _bubble.SetResourceReference(Border.BackgroundProperty, "Panel");
        _bubble.SetResourceReference(Border.BorderBrushProperty, "Track");
        _name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _stage.RenderTransform = _slide;
        _catch.VerticalAlignment = VerticalAlignment.Bottom;
        _catch.HorizontalAlignment = HorizontalAlignment.Left;
        _stage.Children.Add(_plate);
        _split.SetResourceReference(Border.BackgroundProperty, "Track");
        _stage.Children.Add(_split);
        _status = new(app, host, this, true) { VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = new TransformGroup { Children = { _slide, _shift } } };
        // Lebarnya berubah bersama isinya, misalnya jam; ikon aplikasi menyesuaikan.
        _status.SizeChanged += (_, _) => { if (Tail > 0 && Shape(_tiles.Count(t => t.Kind != DockKind.Separator), _tiles.Count(t => t.Kind == DockKind.Separator))) Sync(); Wake(); };
        var root = new Grid();
        root.Children.Add(_catch);
        root.Children.Add(_stage);
        root.Children.Add(_status);
        root.Children.Add(_edge);
        Content = root;

        MouseMove += (_, e) => PointerMove(e.GetPosition(this), e.LeftButton == MouseButtonState.Pressed);
        MouseEnter += (_, _) => { _leaveDelay.Stop(); PointerMove(Mouse.GetPosition(this), false); };
        MouseLeave += (_, _) => { if (_dragged is null) _leaveDelay.Start(); };
        _leaveDelay.Tick += (_, _) =>
        {
            _leaveDelay.Stop();
            if (!IsMouseOver && _dragged is null) Leave();
        };
        // Ditandai selesai: tombol bawaan akan menahan mouse sendiri dan menghalangi geseran.
        // Ikon sistem di ujungnya tetap tombol biasa.
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (Find<StatusStrip>(e.OriginalSource) is not null) { _pressed = null; return; }
            PointerDown(TileAt(e.OriginalSource), e.GetPosition(this));
            e.Handled = true;
        };
        // Klik yang menutup menu Dock hanya sampai ke sini, dan tetap berlaku untuk ikon di bawahnya.
        MouseLeftButtonDown += (_, e) => { if (Find<StatusStrip>(e.OriginalSource) is null) PointerDown(TileAt(e.OriginalSource), e.GetPosition(this)); };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_dragged is null && Find<StatusStrip>(e.OriginalSource) is not null) { _pressed = null; return; }
            e.Handled = true;
            PointerUp(TileAt(e.OriginalSource), Keyboard.Modifiers);
        };
        LostMouseCapture += (_, _) => { if (_dragged is not null) EndDrag(false); };
        MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle && TileAt(e.OriginalSource) is { } tile) _host.Actions.Launch(this, tile); };
        MouseRightButtonUp += (_, e) => { e.Handled = true; var tile = TileAt(e.OriginalSource); Leave(); _host.Menus.Open(this, tile); };
        DragOver += OnFilesOver;
        Drop += OnFiles;
        DragLeave += (_, _) => Leave();
    }

    public string Device => _monitor.Device;
    public nint Handle => _hwnd;
    public IReadOnlyList<DockTile> Tiles => _tiles;
    /// <summary>Digambar di luar layar tanpa menyentuh Windows, untuk pemeriksa tampilan.</summary>
    internal (int X, int Y)? Fixed { get; init; }

    private AppSettings Settings => _app.Settings.Current;
    private double Wide => _monitor.Width / _dpi;

    public void Open()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnMessage);
        Guard.Keep(this);
        _bar = new(_hwnd);
        Apply();
        Show();
        Locate();
    }

    /// <summary>Menerapkan pengaturan, isi, dan ukuran terbaru.</summary>
    public void Apply()
    {
        if (_hwnd == 0) return;
        var s = Settings;
        Theme.Fill(Resources, s, s.DockTheme);
        _dpi = Fixed is not null ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        _place = s.DockPlace;
        _largest = IsBar ? 1 : s.DockMagnify / 100.0;
        (_edge.Height, _edge.VerticalAlignment) = (4, VerticalAlignment.Bottom);
        _edge.Visibility = s.DockHiding == DockHiding.Never ? Visibility.Collapsed : Visibility.Visible;
        _plate.Opacity = s.DockFade / 100.0;
        (_status.HorizontalAlignment, _status.Margin) = IsBar ? (HorizontalAlignment.Right, new Thickness(0, 0, EndGap, 0)) : (HorizontalAlignment.Left, default);
        (_shift.X, _shift.Y) = (0, 0);
        Sync();
        BarItem[] system = [BarItem.Language, BarItem.Bluetooth, BarItem.Wifi, BarItem.Volume, BarItem.Battery, BarItem.Notifications, BarItem.Clock];
        bool status = s.DockSystem == DockSystem.Always || s.DockSystem == DockSystem.Wide && IsBar;
        _status.Build(!status ? [] : s.DockTray ? [BarItem.Tray, .. system] : system, Math.Min(40, _plateHeight - 8));
        Locate();
        _ = DressAsync();
        Wake();
    }

    private bool IsBar => Settings.DockLayout == DockLayout.Taskbar;
    private double SideGap => (IsBar ? EndGap : Math.Max(6, _bottom)) + _pad;
    /// <summary>Tempat untuk ikon sistem di kanan ikon aplikasi, di luar tepi alasnya; 0 bila tidak tampil.</summary>
    private double Tail => _status.Children.Count == 0 || _status.ActualWidth < 1 ? 0 : IsBar ? _status.ActualWidth + SplitGap : _status.ActualWidth + SplitGap * 2 + 1 + EndGap - _pad;

    /// <summary>Menghitung ukuran semua bagian. Bila isinya tidak muat di lebar layar, namanya disempitkan lalu disembunyikan, baru ikonnya mengecil.</summary>
    /// <returns>Benar bila ada yang berubah.</returns>
    private bool Shape(int icons, int separators)
    {
        var s = Settings;
        var before = (_size, _gap, _pad, _plateHeight, _bottom, _height, Width);
        _bottom = IsBar ? 0 : s.DockMargin;
        double label = s.DockLabels ? 74 : 0; // cukup untuk nama seperti "File Explorer"
        for (_size = s.DockSize; ;)
        {
            _gap = Math.Max(s.DockSpacing, label - _size);
            _names = label > 0;
            _pad = Math.Round(Math.Max(_size * 0.2, _names ? _gap / 2 + 4 : 0));
            double total = icons * _size + separators * Math.Round(_size * 0.3) + _gap * Math.Max(0, icons + separators - 1);
            if (total <= Wide - SideGap * 2 - Tail || _size <= 20) break;
            if (label > 52) label -= 4;
            else if (_names) label = 0;
            else _size -= 2;
        }
        _plateHeight = _pad + _size + 10 + (_names ? 16 : 0);
        double head = _size * (_largest - 1) + BounceHeight + 44;
        (_height, Width) = (head + _plateHeight + _bottom, Wide);
        (Height, _status.Height) = (_height, _plateHeight);
        return before != (_size, _gap, _pad, _plateHeight, _bottom, _height, Width);
    }

    private async Task DressAsync()
    {
        var s = Settings;
        bool light = Theme.IsLightFor(s.DockTheme);
        var glass = s.DockMaterial == DockMaterial.Glass ? await _host.Glass.GetAsync(_monitor, s.DockBlur) : null;
        _plate.Dress(glass, light, s.DockOpacity, s.DockLayout == DockLayout.Taskbar ? 0 : s.DockCorner, s.DockBorder);
    }

    /// <summary>Menyamakan ikon dengan isi Dock dan aplikasi yang berjalan.</summary>
    public void Sync()
    {
        // Selama satu penataan, Windows bisa menyela dengan kabar lain, misalnya layar yang berubah; susulannya menunggu yang ini selesai.
        if (_syncing) { _again = true; return; }
        _syncing = true;
        try
        {
            int most = 4;
            do { _again = false; SyncOnce(); } while (_again && --most > 0);
        }
        finally { _syncing = false; }
        if (_again) Dispatcher.BeginInvoke(Sync);
    }

    private bool _syncing, _again;

    private void SyncOnce()
    {
        if (_hwnd == 0) return;
        var s = Settings;
        var wanted = _host.Entries();
        if (Shape(wanted.Count(e => e.Pin?.Kind != DockKind.Separator), wanted.Count(e => e.Pin?.Kind == DockKind.Separator))) Locate();
        // Beberapa isi bisa persis sama, misalnya pemisah; masing-masing tetap memegang ikonnya sendiri.
        var old = _tiles.GroupBy(t => t.Key).ToDictionary(g => g.Key, g => new Queue<DockTile>(g.OrderBy(t => t.IsLeaving)));
        var next = new List<DockTile>();
        foreach (var (pin, running) in wanted)
        {
            var tile = old.TryGetValue(DockTile.KeyOf(pin, running), out var same) && same.Count > 0 ? same.Dequeue() : null;
            if (tile is { IsLeaving: false }) (tile.Pin, tile.Running) = (pin, running);
            else
            {
                if (tile is not null) Discard(tile);
                tile = new DockTile(_app, pin, running);
                // Mouse ditangani sendiri untuk geseran; klik di sini datang dari pembaca layar.
                var shown = tile;
                tile.Click += (_, _) => _host.Actions.Click(this, shown, ModifierKeys.None);
                tile.Presence = IsLoaded && SystemParameters.ClientAreaAnimation ? 0 : 1;
                _stage.Children.Add(tile);
                _stage.Children.Add(tile.Dot);
                _stage.Children.Add(tile.Label);
            }
            next.Add(tile);
        }
        // Yang pergi menyusut dulu di tempatnya.
        foreach (var gone in old.Values.SelectMany(q => q))
        {
            gone.IsLeaving = true;
            if (gone.Presence <= 0 || !SystemParameters.ClientAreaAnimation) { Discard(gone); continue; }
            next.Insert(Math.Min(next.Count, _tiles.IndexOf(gone)), gone);
        }
        _tiles.Clear();
        _tiles.AddRange(next);
        _stage.Children.Remove(_bubble);
        _stage.Children.Add(_bubble);
        foreach (var tile in next)
        {
            tile.Build(_size, _largest, _dpi, s.DockIconFolder, Theme.IsLightFor(s.DockTheme), _host.IsTrashEmpty);
            tile.Label.Visibility = _names && tile.Kind != DockKind.Separator ? Visibility.Visible : Visibility.Collapsed;
            if (tile.Label.Text != tile.Title) tile.Label.Text = tile.Title;
            if (tile.Running is not null) tile.BounceFrom = null; // sudah terbuka
        }
        Mark();
        Wake();
    }

    public void Mark()
    {
        foreach (var tile in _tiles.ToArray())
            tile.Mark(tile.Running?.Windows.Any(w => w.Handle == _host.Running.Active) == true, tile.Running is { } app && _host.Running.IsFlashing(app));
        Wake();
    }

    public void RefreshStatus() { if (!_full) _status.Refresh(); }

    /// <summary>Melompat sampai aplikasinya terbuka.</summary>
    public void Bounce(DockTile tile, int times)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        (tile.BounceFrom, tile.Bounces) = (TimeSpan.Zero, times);
        Wake();
    }

    /// <summary>Letak ikon ini di layar dalam piksel, untuk tujuan animasi minimize.</summary>
    public ScreenRect? PlaceOf(DockTile tile)
    {
        if (!IsVisible || _hidden > 0.5) return null;
        var at = tile.TransformToAncestor(this).TransformBounds(new Rect(0, 0, tile.Width, tile.Height));
        var (x, y) = OverlayWindow.Position(_hwnd);
        return new(x + (int)(at.X * _dpi), y + (int)(at.Y * _dpi), (int)(at.Width * _dpi), (int)(at.Height * _dpi));
    }

    /// <summary>Tempat ikon ini saat Dock diam, menurut jendela Dock.</summary>
    public Rect RestOf(DockTile tile)
    {
        var (widths, left) = Row(null);
        int index = _tiles.IndexOf(tile);
        for (int i = 0; i < index; i++) left += widths[i] + _gap;
        return new(left, _height - _bottom - _plateHeight - 8, index >= 0 ? widths[index] : 0, _plateHeight + 8);
    }

    public Rect PlateArea => _plateArea;

    /// <summary>Letak di layar untuk panel seukuran ini, tepat di atas ikonnya dan tidak keluar dari layar.</summary>
    public (int Left, int Top) Above(DockTile tile, double width, double height, double gap)
    {
        var rest = RestOf(tile);
        double plate = _height - _bottom - _plateHeight, top = Math.Min(plate, plate + _pad - _size * (_largest - 1));
        double left = Math.Clamp(rest.X + rest.Width / 2 - width / 2, gap, Math.Max(gap, Wide - width - gap));
        var (x, y) = OverlayWindow.Position(_hwnd);
        return (x + (int)Math.Round(left * _dpi), y + (int)Math.Round((top - gap - height) * _dpi));
    }

    /// <summary>Menyembunyikan nama ikon yang ditunjuk, karena panelnya muncul di tempat yang sama.</summary>
    public void HideName() => _bubble.Play(OpacityProperty, 0, 60);

    private void ClosePeek() { if (_host.Peek.IsOpenOn(this)) _host.Peek.Close(); }

    /// <summary>Titik tengah ikon ini dari kiri layar, 0 sampai 1.</summary>
    public double CenterOf(DockTile tile) => RestOf(tile) is var r ? (r.X + r.Width / 2) / Wide : 0.5;

    /// <summary>Memeriksa apakah ada jendela atau aplikasi layar penuh di tempat Dock.</summary>
    public void CheckSpace()
    {
        if (_hwnd == 0 || Fixed is not null) return;
        var s = Settings;
        bool full = _app.IsFullscreenOn(_monitor);
        if (full != _full) { _full = full; if (full) { Hide(); ClosePeek(); } else { Show(); Locate(); } }
        CheckDesktop();
        bool hide = s.DockHiding switch
        {
            DockHiding.Always => true,
            DockHiding.WhenCovered => Covered(),
            _ => false,
        };
        if (hide == _hide) return;
        _hide = hide;
        Wake();
    }

    // Win+D menaikkan desktop ke depan semua jendela biasa. Dock yang boleh tertutup jendela justru dibutuhkan di sana.
    private void CheckDesktop()
    {
        bool under = Settings is { DockSpace: DockSpace.Under, DockHiding: DockHiding.Never };
        if (!under && !_raised) return;
        nint front = OverlayWindow.Foreground();
        bool raised = under && (_raised ? ForegroundWatch.IsOnDesktop(front) : ForegroundWatch.IsBehindDesktop(_hwnd));
        if (raised == _raised) return;
        _raised = raised;
        Locate();
        if (under && !raised && front != 0 && !AppWindows.IsTopmost(front)) OverlayWindow.PlaceBelow(_hwnd, front);
    }

    private bool Covered()
    {
        var (x, y) = OverlayWindow.Position(_hwnd);
        var mine = new Rect(x + _restArea.X * _dpi, y + _restArea.Y * _dpi, Math.Max(1, _restArea.Width * _dpi), Math.Max(1, _restArea.Height * _dpi));
        return _host.Running.Apps.SelectMany(a => a.Windows).Any(w => w.Monitor == Device && !AppWindows.IsMinimized(w.Handle) && AppWindows.Bounds(w.Handle) is var b && mine.IntersectsWith(new Rect(b.Left, b.Top, b.Width, b.Height)));
    }

    public void MoveTo(MonitorBounds monitor)
    {
        if (_monitor == monitor) return;
        _monitor = monitor;
        Apply();
    }

    /// <param name="again">Windows meminta tempatnya dihitung ulang.</param>
    private void Locate(bool again = false)
    {
        if (_hwnd == 0) return;
        if (Fixed is { } at) { OverlayWindow.Move(_hwnd, at.X, at.Y); return; }
        var s = Settings;
        // Tetap dipesan saat ada aplikasi layar penuh, supaya jendela lain tidak berubah ukuran bolak-balik.
        bool reserve = s.DockSpace == DockSpace.Reserve && s.DockHiding == DockHiding.Never;
        int bottom;
        if (reserve) { var place = _bar!.Reserve(false, _monitor, (int)Math.Ceiling((_plateHeight + _bottom + (_bottom > 0 ? Math.Min(6, _bottom) : 0)) * _dpi), again); bottom = place.Top + place.Height; }
        else
        {
            _bar!.Release();
            var area = DisplayInfo.WorkAreas().FirstOrDefault(a => a.Device == Device);
            // Taskbar yang tampak tetap di bawah Dock.
            bottom = area.Scale > 0 && !(s.DockHideTaskbar && s.DockOn) ? area.Top + area.Height : _monitor.Top + _monitor.Height;
        }
        OverlayWindow.SetTopmost(_hwnd, _raised || s.DockSpace != DockSpace.Under || s.DockHiding != DockHiding.Never);
        OverlayWindow.Move(_hwnd, _monitor.Left, bottom - (int)Math.Round(_height * _dpi));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Apply);
    }

    private nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message == AppBar.ExplorerStarted) { _bar!.Forget(); Dispatcher.BeginInvoke(() => Locate()); return 0; }
        if (message != AppBar.Message || w != 1 || _moving) return 0; // 1: tempat harus dihitung ulang
        _moving = true;
        Dispatcher.BeginInvoke(() =>
        {
            Locate(true);
            _moving = false;
        });
        return 0;
    }

    protected override void OnClosed(EventArgs e)
    {
        ClosePeek();
        CompositionTarget.Rendering -= OnFrame;
        _bar?.Release();
        _hwnd = 0;
        _leaveDelay.Stop();
        base.OnClosed(e);
    }

    // ---- Gerakan ----

    internal void Wake()
    {
        if (_framing || _hwnd == 0) return;
        _framing = true;
        _pacer.Reset();
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (!_pacer.TryAdvance(now, _app.AnimationFps(), out double dt)) return;

        bool animate = SystemParameters.ClientAreaAnimation, busy = false;
        double target = _inside && _dragged is null ? 1 : 0;
        _strength = Near(_strength, target, dt, 0.055);
        _pull = _strength < 0.02 ? _mouse : Near(_pull, _mouse, dt, 0.022, 0.05);
        double hidden = _hide && !_inside && _dragged is null && !_host.Menus.IsOpenOn(this) && !_host.Peek.IsOpenOn(this) && _status.Current?.IsOpen != true ? 1 : 0;
        _hidden = Near(_hidden, hidden, dt, 0.07);
        _stage.IsHitTestVisible = _status.IsHitTestVisible = hidden == 0;
        for (int i = _tiles.Count - 1; i >= 0; i--)
        {
            var tile = _tiles[i];
            tile.Presence = Near(tile.Presence, tile.IsLeaving ? 0 : 1, dt, 0.06);
            if (tile.IsLeaving && tile.Presence <= 0) { _tiles.RemoveAt(i); Discard(tile); continue; }
            busy |= tile.Presence != (tile.IsLeaving ? 0 : 1);
            if (tile.BounceFrom is { } from)
            {
                if (from == TimeSpan.Zero) tile.BounceFrom = now;
                else if (now - from > BounceTime * tile.Bounces) tile.BounceFrom = null;
                busy = true;
            }
        }
        busy |= _strength != target || _hidden != hidden || _pull != _mouse && _inside || _dragged is not null;
        Arrange(now, !busy);
        if (busy) return;
        _framing = false;
        CompositionTarget.Rendering -= OnFrame;

        double Near(double value, double goal, double time, double speed, double close = 0.004) =>
            !animate || Math.Abs(goal - value) < close ? goal : goal + (value - goal) * Math.Exp(-time / speed);
    }

    /// <summary>Lebar tiap isi dan ujung kirinya, tanpa ikon yang digeser tetapi dengan celah untuknya.</summary>
    private (List<double> Widths, double Left) Row(DockTile? without)
    {
        var widths = _widths;
        widths.Clear();
        foreach (var tile in _tiles)
            if (tile != without) widths.Add(tile.BaseWidth * tile.Presence);
        if (without is not null && _gapAt >= 0) widths.Insert(Math.Min(_gapAt, widths.Count), without.BaseWidth);
        double total = widths.Sum() + _gap * Math.Max(0, widths.Count - 1), side = SideGap, tail = Tail, last = Wide - side - total - tail;
        // Di Dock selebar layar, ikon sistem menempel di kanan; di Dock melayang keduanya satu deretan.
        return (widths, _place switch { DockPlace.Left => side, DockPlace.Right => last, _ => IsBar ? Math.Min((Wide - total) / 2, last) : (Wide - total - tail) / 2 });
    }

    private List<DockTile> RowTiles()
    {
        _row.Clear();
        if (_dragged is null) return _tiles;
        foreach (var tile in _tiles)
            if (tile != _dragged) _row.Add(tile);
        return _row;
    }

    // Pengukuran dengan lintasan kursor tetap, tanpa bergantung pada kecepatan monitor.
    internal void SampleFrame(double x)
    {
        if (Fixed is null) return;
        _pull = x;
        _strength = 1;
        Arrange(TimeSpan.Zero, false);
    }

    private void Arrange(TimeSpan now, bool settled)
    {
        var (widths, left) = Row(_dragged);
        var tiles = RowTiles();
        var slots = _slots = DockMath.Layout(widths, _size, _gap, _pull - left, _largest, _strength, _place, _slots);
        double floor = _height - _bottom, icons = floor - 10 - (_names ? 16 : 0);
        for (int i = 0, slot = 0; i < tiles.Count; i++, slot++)
        {
            if (slot == _gapAt && _dragged is not null) slot++;
            var tile = tiles[i];
            var at = slots[slot];
            double jump = 0;
            if (tile.BounceFrom is { } from && from > TimeSpan.Zero)
            {
                double beats = (now - from) / BounceTime;
                jump = BounceHeight * Math.Abs(Math.Sin(beats * Math.PI)) * Math.Pow(0.8, Math.Floor(beats));
            }
            double x = left + at.Left, center = x + at.Width / 2;
            tile.Move(x, icons - jump, at.Scale, settled);
            if (tile.Dot.Visibility == Visibility.Visible)
            {
                double dotLeft = center - tile.Dot.Width / 2;
                if (Canvas.GetLeft(tile.Dot) != dotLeft) Canvas.SetLeft(tile.Dot, dotLeft);
                if (Canvas.GetTop(tile.Dot) != floor - 7) Canvas.SetTop(tile.Dot, floor - 7);
                if (tile.Dot.Opacity != tile.Presence) tile.Dot.Opacity = tile.Presence;
            }
            if (tile.Label.Visibility != Visibility.Visible) continue;
            if (tile.Label.Width != at.Width + _gap) tile.Label.Width = at.Width + _gap;
            Canvas.SetLeft(tile.Label, center - tile.Label.Width / 2);
            if (Canvas.GetTop(tile.Label) != icons + 1) Canvas.SetTop(tile.Label, icons + 1);
        }
        if (_dragged is { } dragged)
        {
            dragged.Move(_dragAt.X - _size / 2, _dragAt.Y + _size / 2, 1.08, false);
            dragged.Dot.Visibility = dragged.Label.Visibility = Visibility.Hidden;
        }

        double start = slots.Length > 0 ? left + slots[0].Left - _pad : Wide / 2 - _size, end = slots.Length > 0 ? left + slots[^1].Left + slots[^1].Width + _pad : Wide / 2 + _size;
        bool joined = !IsBar && Tail > 0;
        _split.Visibility = joined ? Visibility.Visible : Visibility.Collapsed;
        if (joined)
        {
            double line = end - _pad + SplitGap;
            _split.Height = Math.Round(_plateHeight * 0.5);
            Canvas.SetLeft(_split, line);
            Canvas.SetTop(_split, floor - _plateHeight + (_plateHeight - _split.Height) / 2);
            (_shift.X, _shift.Y) = (line + 1 + SplitGap, -_bottom);
            end = _shift.X + _status.ActualWidth + EndGap;
        }
        _plateArea = IsBar ? new(0, floor - _plateHeight, Wide, _plateHeight) : new(start, floor - _plateHeight, Math.Max(0, end - start), _plateHeight);
        // Area benturan tidak mengikuti pembesaran ikon atau gerak alas.
        if (IsBar || slots.Length == 0) _restArea = _plateArea;
        else
        {
            double restWidth = widths.Sum() + _gap * (widths.Count - 1) + _pad + (joined ? SplitGap * 2 + 1 + _status.ActualWidth + EndGap : _pad);
            _restArea = new(left - _pad, floor - _plateHeight, restWidth, _plateHeight);
        }
        double screenTop = -(_monitor.Height / _dpi - _height); // jendela Dock menempel di dasar layar
        _plate.Move(_plateArea, new(0, screenTop, Wide, _monitor.Height / _dpi));
        // Area penahan diam di layar, terpisah dari alas yang bergerak.
        double extra = _inside ? Math.Max(16, _size * (_largest - 1) - _pad + 12) : 0;
        double x0 = Math.Max(0, Math.Min(_restArea.Left, _plateArea.Left) - (_inside ? 6 : 0));
        double x1 = Math.Min(Wide, Math.Max(_restArea.Right, _plateArea.Right) + (_inside ? 6 : 0));
        _catch.Width = Math.Max(0, x1 - x0);
        _catch.Height = _bottom + _plateHeight + extra;
        _catch.Margin = new Thickness(x0, 0, 0, 0);
        _catch.Visibility = _inside || _hidden == 0 ? Visibility.Visible : Visibility.Collapsed;
        (_edge.Width, _edge.HorizontalAlignment, _edge.Margin) = (_restArea.Width, HorizontalAlignment.Left, new Thickness(_restArea.X, 0, 0, 0));
        _edge.IsHitTestVisible = !_inside && _hidden > 0;
        _slide.Y = _hidden * (_plateHeight + _bottom + 10);
        Point(slots, tiles, left, icons);
    }

    private void Point(DockMath.Slot[] slots, List<DockTile> tiles, double left, double icons)
    {
        int index = _inside && _dragged is null && _strength > 0.3 && !_host.Menus.IsOpenOn(this) ? DockMath.Hit(slots, _pull - left, _gap) : -1;
        var tile = index >= 0 && index < tiles.Count && tiles[index].Kind != DockKind.Separator ? tiles[index] : null;
        if (tile != _under)
        {
            _under = tile;
            _host.Peek.Hover(this, tile);
            // Pilihan jendela sudah memuat judulnya.
            if (tile is not null && !Settings.DockLabels && !(_host.Peek.IsOpen && tile is { Kind: DockKind.App, Running: not null })) { _name.Text = tile.Title; _bubble.Play(OpacityProperty, 1, 90); }
            else _bubble.Play(OpacityProperty, 0, 110);
        }
        if (tile is null) return;
        _name.MaxWidth = 320;
        _bubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = _bubble.DesiredSize.Width, center = left + slots[index].Left + slots[index].Width / 2;
        Canvas.SetLeft(_bubble, Math.Clamp(center - width / 2, 6, Math.Max(6, Wide - width - 6)));
        Canvas.SetTop(_bubble, icons - _size * slots[index].Scale - _bubble.DesiredSize.Height - 8);
    }

    private void Discard(DockTile tile)
    {
        _stage.Children.Remove(tile);
        _stage.Children.Remove(tile.Dot);
        _stage.Children.Remove(tile.Label);
    }

    // ---- Mouse ----

    internal void PointerMove(Point at, bool down)
    {
        _mouse = at.X;
        if (_pressed is not null && _dragged is null && down && (at - _pressAt).Length > DragStart && _pressed.Kind != DockKind.Separator) BeginDrag();
        if (_dragged is not null)
        {
            _dragAt = at;
            var others = RowTiles();
            int into = -1;
            if (at.Y <= _height - _bottom - _plateHeight - DropOut) _gapAt = -1;
            else
            {
                _gapAt = Math.Min(_gapAt, others.Count); // ikon lain bisa hilang selagi yang ini digeser
                var (widths, left) = Row(_dragged);
                if (_gapAt < 0) { _gapAt = DockMath.DropIndex(widths, _gap, at.X - left); (widths, left) = Row(_dragged); }
                bool app = _dragged.Kind == DockKind.App;
                (_gapAt, into) = DockMath.Drag(widths, _gap, _gapAt, at.X - left, i => app && others[i].Kind == DockKind.Group);
            }
            Target(into < 0 ? null : others[into]);
        }
        _inside = true;
        Wake();
    }

    private void Target(DockTile? group)
    {
        if (_into == group) return;
        if (_into is not null) _into.IsTarget = false;
        _into = group;
        if (group is not null) group.IsTarget = true;
    }

    private void Leave()
    {
        _inside = false;
        Wake();
    }

    private static TPart? Find<TPart>(object source) where TPart : class
    {
        for (var d = source as DependencyObject; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is TPart found) return found;
        return null;
    }

    /// <summary>Ikon di titik ini. Celah antar ikon dan tepi layar di bawahnya milik ikon yang sedang disorot.</summary>
    private DockTile? TileAt(object source) => Find<DockTile>(source) ?? (Find<StatusStrip>(source) is null ? _under : null);

    internal void PointerDown(DockTile? tile, Point at)
    {
        (_pressed, _pressAt) = (tile, at);
        _host.Peek.Close();
    }

    internal void PointerUp(DockTile? tile, ModifierKeys keys)
    {
        var pressed = _pressed;
        _pressed = null;
        if (_dragged is not null) EndDrag(true);
        else if (pressed is not null && tile == pressed) _host.Actions.Click(this, pressed, keys);
    }

    private void BeginDrag()
    {
        _dragged = _pressed;
        _gapAt = _tiles.IndexOf(_dragged!); // celahnya mulai dari tempat asalnya, jadi isi lain belum bergerak
        Panel.SetZIndex(_dragged!, 5);
        if (Fixed is null) CaptureMouse();
    }

    private void EndDrag(bool keep)
    {
        var dragged = _dragged!;
        (int place, var into, _dragged, _pressed, _gapAt) = (_gapAt, _into, null, null, -1);
        Target(null);
        ReleaseMouseCapture();
        Panel.SetZIndex(dragged, 0);
        if (keep) _host.Actions.Drop(_tiles, dragged, place, into);
        Sync();
        _inside = IsMouseOver;
        Wake();
    }

    // ---- Berkas yang diseret dari Explorer ----

    private void OnFilesOver(object sender, DragEventArgs e)
    {
        _mouse = e.GetPosition(this).X;
        _inside = true;
        Wake();
        var tile = TileAt(e.OriginalSource);
        e.Effects = e.Data.GetDataPresent(AppFormat) ? DragDropEffects.Link : !e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.None : tile?.Kind == DockKind.Trash ? DragDropEffects.Move : DragDropEffects.Link;
        e.Handled = true;
    }

    private void OnFiles(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var tile = TileAt(e.OriginalSource);
        Leave();
        if (e.Data.GetData(AppFormat) is string app && app.Split('\n') is [var name, var target]) _host.Actions.Pin(new(name, target));
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) _host.Actions.DropFiles(tile, files);
    }

    private static Brush Almost()
    {
        var brush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // tidak terlihat, tetapi masih menerima mouse
        brush.Freeze();
        return brush;
    }
}
