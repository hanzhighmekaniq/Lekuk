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
    private const double BounceHeight = 16, DragStart = 6, DropOut = 70;
    private static readonly TimeSpan BounceTime = TimeSpan.FromMilliseconds(460);

    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly Canvas _stage = new();
    private readonly DockPlate _plate = new();
    private readonly Rectangle _catch = new() { Fill = Almost(), RadiusX = 8, RadiusY = 8 }, _edge = new() { Fill = Almost() };
    private readonly Border _bubble = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 5, 11, 6), BorderThickness = new Thickness(1), Opacity = 0, IsHitTestVisible = false };
    private readonly TextBlock _name = new() { FontSize = 13 };
    private readonly TranslateTransform _slide = new();
    private readonly StatusStrip _status;
    private readonly List<DockTile> _tiles = [];
    private AppBar? _bar;
    private nint _hwnd;
    private MonitorBounds _monitor;
    private double _dpi = 1, _size, _gap, _pad, _largest, _bottom, _height, _plateHeight;
    private DockPlace _place;
    private double _mouse, _pull, _strength, _hidden;
    private bool _inside, _hide, _full, _moving, _framing;
    private TimeSpan _last;
    private DockTile? _under, _pressed, _dragged, _into;
    private Point _pressAt, _dragAt;
    private int _gapAt = -1;
    private Rect _plateArea;

    public DockWindow(AppServices app, DockHost host, MonitorBounds monitor)
    {
        (_app, _host, _monitor) = (app, host, monitor);
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = (T("Dock"), WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, false, false, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Lekuk;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(FontFamilyProperty, "TextFont");
        AllowDrop = true;

        _bubble.Child = _name;
        _bubble.SetResourceReference(Border.BackgroundProperty, "Panel");
        _bubble.SetResourceReference(Border.BorderBrushProperty, "Track");
        _name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _stage.RenderTransform = _slide;
        _stage.Children.Add(_catch);
        _stage.Children.Add(_plate);
        _status = new(app, host, this, true) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 0), RenderTransform = _slide };
        var root = new Grid();
        root.Children.Add(_stage);
        root.Children.Add(_status);
        root.Children.Add(_edge);
        Content = root;

        MouseMove += (_, e) => PointerMove(e.GetPosition(this), e.LeftButton == MouseButtonState.Pressed);
        MouseLeave += (_, _) => { if (_dragged is null) Leave(); };
        // Ditandai selesai: tombol bawaan akan menahan mouse sendiri dan menghalangi geseran.
        PreviewMouseLeftButtonDown += (_, e) => { PointerDown(TileOf(e.OriginalSource), e.GetPosition(this)); e.Handled = true; };
        PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; PointerUp(TileOf(e.OriginalSource), Keyboard.Modifiers); };
        LostMouseCapture += (_, _) => { if (_dragged is not null) EndDrag(false); };
        MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle && TileOf(e.OriginalSource) is { } tile) _host.Actions.Launch(this, tile); };
        MouseRightButtonUp += (_, e) => { e.Handled = true; Leave(); _host.Menus.Open(this, TileOf(e.OriginalSource)); };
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
        (_size, _place) = (s.DockSize, s.DockPlace);
        _gap = s.DockLabels ? Math.Max(s.DockSpacing, 74 - _size) : s.DockSpacing; // cukup untuk nama seperti "File Explorer"
        _pad = Math.Round(Math.Max(_size * 0.2, s.DockLabels ? _gap / 2 + 4 : 0));
        _largest = s.DockLayout == DockLayout.Taskbar ? 1 : s.DockMagnify / 100.0;
        double labels = s.DockLabels ? 16 : 0;
        _plateHeight = _pad + _size + 10 + labels;
        _bottom = s.DockLayout == DockLayout.Taskbar ? 0 : s.DockMargin;
        double head = _size * (_largest - 1) + BounceHeight + 44;
        (_height, Width) = (head + _plateHeight + _bottom, Wide);
        Height = _height;
        (_edge.Height, _edge.VerticalAlignment) = (2, VerticalAlignment.Bottom);
        bool status = s.DockLayout == DockLayout.Taskbar && s.DockStatus;
        _status.Build(status ? [BarItem.Tray, BarItem.Language, BarItem.Bluetooth, BarItem.Wifi, BarItem.Volume, BarItem.Battery, BarItem.Notifications, BarItem.Clock] : [], Math.Min(40, _plateHeight - 8));
        _status.Height = _plateHeight;
        _edge.Visibility = s.DockHiding == DockHiding.Never ? Visibility.Collapsed : Visibility.Visible;
        Sync();
        Locate();
        _ = DressAsync();
        Wake();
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
        if (_hwnd == 0) return;
        var s = Settings;
        var wanted = _host.Entries();
        var old = _tiles.GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.Last());
        foreach (var extra in _tiles.Except(old.Values)) Discard(extra); // dua isi yang persis sama
        var next = new List<DockTile>();
        foreach (var (pin, running) in wanted)
        {
            if (old.Remove(DockTile.KeyOf(pin, running), out var tile) && !tile.IsLeaving) (tile.Pin, tile.Running) = (pin, running);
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
        foreach (var gone in old.Values)
        {
            gone.IsLeaving = true;
            if (gone.Presence <= 0 || !SystemParameters.ClientAreaAnimation) { Discard(gone); continue; }
            next.Insert(Math.Min(next.Count, _tiles.IndexOf(gone)), gone);
        }
        _tiles.Clear();
        _tiles.AddRange(next);
        _stage.Children.Remove(_bubble);
        _stage.Children.Add(_bubble);
        foreach (var tile in _tiles)
        {
            tile.Build(_size, _largest, _dpi, s.DockIconFolder, Theme.IsLightFor(s.DockTheme), _host.IsTrashEmpty);
            tile.Label.Visibility = s.DockLabels && tile.Kind != DockKind.Separator ? Visibility.Visible : Visibility.Collapsed;
            if (tile.Label.Text != tile.Title) tile.Label.Text = tile.Title;
            if (tile.Running is not null) tile.BounceFrom = null; // sudah terbuka
        }
        Mark();
        Wake();
    }

    public void Mark()
    {
        foreach (var tile in _tiles)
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

    /// <summary>Titik tengah ikon ini dari kiri layar, 0 sampai 1.</summary>
    public double CenterOf(DockTile tile) => RestOf(tile) is var r ? (r.X + r.Width / 2) / Wide : 0.5;

    /// <summary>Memeriksa apakah ada jendela atau aplikasi layar penuh di tempat Dock.</summary>
    public void CheckSpace()
    {
        if (_hwnd == 0 || Fixed is not null) return;
        var s = Settings;
        bool full = _monitor.Left == 0 && _monitor.Top == 0 ? _app.IsFullscreen : DisplayInfo.IsFullscreenAppActive(_monitor);
        if (full != _full) { _full = full; if (full) Hide(); else { Show(); Locate(); } }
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

    private bool Covered()
    {
        var (x, y) = OverlayWindow.Position(_hwnd);
        var mine = new Rect(x + _plateArea.X * _dpi, y + _plateArea.Y * _dpi, Math.Max(1, _plateArea.Width * _dpi), Math.Max(1, _plateArea.Height * _dpi));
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
        OverlayWindow.SetTopmost(_hwnd, s.DockSpace != DockSpace.Under || s.DockHiding != DockHiding.Never);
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
        CompositionTarget.Rendering -= OnFrame;
        _bar?.Release();
        _hwnd = 0;
        base.OnClosed(e);
    }

    // ---- Gerakan ----

    internal void Wake()
    {
        if (_framing || _hwnd == 0) return;
        _framing = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_last == TimeSpan.Zero) _last = now - TimeSpan.FromMilliseconds(8);
        double dt = (now - _last).TotalSeconds;
        if (dt < 1.0 / Math.Max(30, _app.AnimationFps()) - 0.0015) return; // mengikuti batas FPS di pengaturan
        _last = now;
        dt = Math.Min(dt, 0.05);

        bool animate = SystemParameters.ClientAreaAnimation, busy = false;
        double target = _inside && _dragged is null ? 1 : 0;
        _strength = Near(_strength, target, dt, 0.055);
        _pull = _strength < 0.02 ? _mouse : Near(_pull, _mouse, dt, 0.022, 0.05);
        double hidden = _hide && !_inside && _dragged is null && !_host.Menus.IsOpenOn(this) && _status.Current?.IsOpen != true ? 1 : 0;
        _hidden = Near(_hidden, hidden, dt, 0.07);
        foreach (var tile in _tiles.ToList())
        {
            tile.Presence = Near(tile.Presence, tile.IsLeaving ? 0 : 1, dt, 0.06);
            if (tile.IsLeaving && tile.Presence <= 0) { _tiles.Remove(tile); Discard(tile); }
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
        var widths = _tiles.Where(t => t != without).Select(t => t.BaseWidth * t.Presence).ToList();
        if (without is not null && _gapAt >= 0) widths.Insert(Math.Min(_gapAt, widths.Count), without.BaseWidth);
        double total = widths.Sum() + _gap * Math.Max(0, widths.Count - 1), side = (Settings.DockLayout == DockLayout.Taskbar ? 8 : Math.Max(6, _bottom)) + _pad;
        return (widths, _place switch { DockPlace.Left => side, DockPlace.Right => Wide - side - total, _ => (Wide - total) / 2 });
    }

    private void Arrange(TimeSpan now, bool settled)
    {
        var (widths, left) = Row(_dragged);
        var tiles = _tiles.Where(t => t != _dragged).ToList();
        var slots = DockMath.Layout(widths, _size, _gap, _pull - left, _largest, _strength, _place);
        double floor = _height - _bottom, icons = floor - 10 - (Settings.DockLabels ? 16 : 0), top = icons;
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
            top = Math.Min(top, icons - _size * at.Scale);
            Canvas.SetLeft(tile.Dot, center - tile.Dot.Width / 2);
            Canvas.SetTop(tile.Dot, floor - 7);
            tile.Dot.Opacity = tile.Presence;
            if (tile.Label.Visibility != Visibility.Visible) continue;
            tile.Label.Width = at.Width + _gap;
            Canvas.SetLeft(tile.Label, center - tile.Label.Width / 2);
            Canvas.SetTop(tile.Label, icons + 1);
        }
        if (_dragged is { } dragged)
        {
            dragged.Move(_dragAt.X - _size / 2, _dragAt.Y + _size / 2, 1.08, false);
            dragged.Dot.Visibility = dragged.Label.Visibility = Visibility.Hidden;
        }

        double start = slots.Length > 0 ? left + slots[0].Left - _pad : Wide / 2 - _size, end = slots.Length > 0 ? left + slots[^1].Left + slots[^1].Width + _pad : Wide / 2 + _size;
        _plateArea = Settings.DockLayout == DockLayout.Taskbar ? new(0, floor - _plateHeight, Wide, _plateHeight) : new(start, floor - _plateHeight, Math.Max(0, end - start), _plateHeight);
        double screenTop = -(_monitor.Height / _dpi - _height); // jendela Dock menempel di dasar layar
        _plate.Move(_plateArea, new(0, screenTop, Wide, _monitor.Height / _dpi));
        // Celah di antara ikon yang membesar dan di bawah alas ikut menangkap mouse, supaya Dock tidak berkedip dan tepi layar tetap terhitung.
        double reach = Math.Min(_plateArea.Y, _strength > 0 ? top : _plateArea.Y);
        (_catch.Width, _catch.Height) = (_plateArea.Width, Math.Max(0, _height - reach));
        Canvas.SetLeft(_catch, _plateArea.X);
        Canvas.SetTop(_catch, reach);
        (_edge.Width, _edge.HorizontalAlignment, _edge.Margin) = (_plateArea.Width, HorizontalAlignment.Left, new Thickness(_plateArea.X, 0, 0, 0));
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
            if (tile is not null && !Settings.DockLabels) { _name.Text = tile.Title; _bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(90))); }
            else _bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(110)));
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
            var others = _tiles.Where(t => t != _dragged).ToList();
            int into = -1;
            if (at.Y <= _height - _bottom - _plateHeight - DropOut) _gapAt = -1;
            else
            {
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

    private static DockTile? TileOf(object source)
    {
        for (var d = source as DependencyObject; d is Visual; d = VisualTreeHelper.GetParent(d))
            if (d is DockTile tile) return tile;
        return null;
    }

    internal void PointerDown(DockTile? tile, Point at) => (_pressed, _pressAt) = (tile, at);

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
        var tile = TileOf(e.OriginalSource);
        e.Effects = e.Data.GetDataPresent(AppFormat) ? DragDropEffects.Link : !e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.None : tile?.Kind == DockKind.Trash ? DragDropEffects.Move : DragDropEffects.Link;
        e.Handled = true;
    }

    private void OnFiles(object sender, DragEventArgs e)
    {
        e.Handled = true;
        Leave();
        if (e.Data.GetData(AppFormat) is string app && app.Split('\n') is [var name, var target]) _host.Actions.Pin(new(name, target));
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) _host.Actions.DropFiles(TileOf(e.OriginalSource), files);
    }

    private static Brush Almost()
    {
        var brush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // tidak terlihat, tetapi masih menerima mouse
        brush.Freeze();
        return brush;
    }
}
