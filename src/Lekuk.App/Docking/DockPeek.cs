using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Pilihan jendela di atas ikon yang ditunjuk, seperti di taskbar Windows.</summary>
public sealed class DockPeek : IDisposable
{
    private const double PictureWidth = 192, PictureHeight = 112, CardWidth = PictureWidth + 16, RowWidth = 330, RowHeight = 34, Inside = 6, Side = 8;
    private const int MostRows = 12;

    private sealed record Card(TextBlock Title, Border? Picture);

    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly DispatcherTimer _wait = new();
    private readonly Dictionary<nint, Card> _cards = [];
    private readonly TranslateTransform _slide = new();
    private readonly Border _panel;
    private (DockWindow Dock, DockTile Tile)? _next, _shown;
    private Window? _view;
    private nint _hwnd, _active;
    private ImageSource? _icon;

    public DockPeek(AppServices app, DockHost host)
    {
        (_app, _host) = (app, host);
        _panel = new() { CornerRadius = new CornerRadius(14), Padding = new Thickness(Inside), BorderThickness = new Thickness(1), RenderTransform = _slide, Opacity = 0 };
        _panel.SetResourceReference(Border.BackgroundProperty, "Panel");
        _panel.SetResourceReference(Border.BorderBrushProperty, "Track");
        _panel.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _wait.Tick += (_, _) =>
        {
            _wait.Stop();
            if (_next is not null) Open();
            else if (_view?.IsMouseOver != true) Close();
        };
        host.Pictures.Changed += Paint;
    }

    public bool IsOpen => _shown is not null;
    public bool IsOpenOn(DockWindow dock) => _shown?.Dock == dock;
    internal Window? View => _view;

    /// <summary>Ikon yang sedang ditunjuk berganti; null bila mouse tidak di atas ikon mana pun.</summary>
    public void Hover(DockWindow dock, DockTile? tile)
    {
        _next = tile is { Kind: DockKind.App, IsLeaving: false, Running.Windows.Length: > 0 } ? (dock, tile) : null;
        _wait.Stop();
        if (_next == _shown) return;
        // Dibuka setelah mouse berhenti sebentar, dan ditutup agak lambat supaya mouse sempat menyeberang ke panelnya.
        _wait.Interval = TimeSpan.FromMilliseconds(tile is null ? 320 : _shown is null ? 380 : 110);
        _wait.Start();
    }

    private void Open()
    {
        _shown = _next;
        var (dock, tile) = _shown!.Value;
        if (_view is null) Create();
        Theme.Fill(_view!.Resources, _app.Settings.Current, _app.Settings.Current.DockTheme);
        Build();
        Locate();
        _panel.IsHitTestVisible = true;
        if (!_view.IsVisible) _view.Show();
        Locate(); // layar lain bisa punya skala lain
        _panel.Play(UIElement.OpacityProperty, 1, 130);
        _slide.Play(TranslateTransform.YProperty, 0, 170, new CubicEase());
        dock.HideName();
        foreach (var (handle, card) in _cards)
            if (card.Picture is not null) _ = _host.Pictures.Take(handle);
        LoadIcon(tile);
    }

    private void Create()
    {
        _view = new Window
        {
            Title = T("Dock"), WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false,
            UseLayoutRounding = true, WindowStartupLocation = WindowStartupLocation.Manual, Topmost = true, Content = _panel, Left = -20000, Top = 0,
        };
        _view.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        _view.SetResourceReference(Control.FontFamilyProperty, "TextFont");
        _hwnd = new WindowInteropHelper(_view).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        Guard.Keep(_view);
        _slide.Y = 8;
        _view.MouseEnter += (_, _) => { if (_shown is null) return; _next = _shown; _wait.Stop(); };
        _view.MouseLeave += (_, _) => { if (_shown is { } at) Hover(at.Dock, null); };
        _view.DpiChanged += (_, _) => _view?.Dispatcher.BeginInvoke(Locate);
    }

    public void Close()
    {
        _wait.Stop();
        (_next, var before, _shown) = (null, _shown, null);
        if (before is null || _view is null) return;
        _panel.IsHitTestVisible = false;
        _slide.Play(TranslateTransform.YProperty, 8, 110);
        _panel.Play(UIElement.OpacityProperty, 0, 110, done: () =>
        {
            if (_shown is not null) return;
            _view?.Hide();
            _panel.Child = null;
            _icon = null;
            _cards.Clear();
        });
        before.Value.Dock.Wake(); // Dock yang disembunyikan boleh turun lagi
    }

    /// <summary>Jendela aplikasinya dibuka, ditutup, atau berganti judul selagi panelnya terbuka.</summary>
    public void Renew()
    {
        if (_shown is not { } at) return;
        if (!at.Dock.Tiles.Contains(at.Tile) || at.Tile is { IsLeaving: true } or not { Running.Windows.Length: > 0 }) { Close(); return; }
        var windows = at.Tile.Running!.Windows;
        // Judul diganti di tempatnya; bila semuanya dibuat ulang, klik yang sedang berlangsung hilang.
        if (_active == _host.Running.Active && windows.Length == _cards.Count && windows.All(w => _cards.ContainsKey(w.Handle)))
        {
            foreach (var window in windows) if (_cards[window.Handle].Title is var title && title.Text != window.Title) title.Text = window.Title;
            return;
        }
        var fresh = windows.Where(w => !_cards.TryGetValue(w.Handle, out var old) || old.Picture is null).ToList();
        Build();
        Locate();
        foreach (var window in fresh)
            if (_cards[window.Handle].Picture is not null) _ = _host.Pictures.Take(window.Handle);
    }

    private void Build()
    {
        var (dock, tile) = _shown!.Value;
        _cards.Clear();
        _active = _host.Running.Active;
        // Urutannya tetap walau jendela lain maju ke depan.
        var windows = tile.Running!.Windows.OrderBy(w => w.Handle).ToList();
        // Bila gambarnya tidak muat berjajar, cukup judulnya.
        bool rows = windows.Count * CardWidth + Inside * 2 + Side * 4 > dock.ActualWidth;
        var list = new StackPanel { Orientation = rows ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var window in windows) list.Children.Add(rows ? Face(window, RowWidth, false) : Face(window, CardWidth, true));
        _panel.Child = rows ? new ScrollViewer { Content = list, MaxHeight = MostRows * RowHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } : list;
        foreach (var window in windows) Paint(window.Handle);
    }

    private Grid Face(AppWindow window, double width, bool picture)
    {
        var icon = new Image { Width = 16, Height = 16, Source = _icon, Tag = "ikon" };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        var title = new TextBlock { Text = window.Title, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 24, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        var line = new DockPanel { Height = picture ? 22 : RowHeight };
        line.Children.Add(icon);
        line.Children.Add(title);
        var stack = new StackPanel();
        stack.Children.Add(line);
        var holder = picture ? new Border { Width = PictureWidth, Height = PictureHeight, Margin = new Thickness(0, 6, 0, 0) } : null;
        if (holder is not null) stack.Children.Add(holder);
        _cards[window.Handle] = new(title, holder);

        var open = Make.Clickable(stack, () => { Close(); AppWindows.Activate(window.Handle); }, "RowButton");
        (open.Focusable, open.Padding) = (false, new Thickness(8, picture ? 5 : 0, 8, picture ? 8 : 0));
        if (window.Handle == _active) open.SetResourceReference(Control.BackgroundProperty, "Soft");
        AutomationProperties.SetName(open, window.Title);
        var close = Make.IconButton("\uE8BB", T("Tutup jendela ini"), () => _app.CloseWindows(window), true);
        (close.Focusable, close.Visibility) = (false, Visibility.Hidden);
        (close.HorizontalAlignment, close.VerticalAlignment, close.Margin) = (HorizontalAlignment.Right, picture ? VerticalAlignment.Top : VerticalAlignment.Center, new Thickness(0, picture ? 3 : 0, 3, 0));
        var face = new Grid { Width = width, Children = { open, close } };
        face.MouseEnter += (_, _) => close.Visibility = Visibility.Visible;
        face.MouseLeave += (_, _) => close.Visibility = Visibility.Hidden;
        return face;
    }

    private void Paint(nint window)
    {
        if (_shown is null || !_cards.TryGetValue(window, out var card) || card.Picture is not { } holder) return;
        if (_host.Pictures.Of(window) is { } picture)
        {
            double fit = Math.Min(PictureWidth / picture.Width, PictureHeight / picture.Height);
            holder.Child = new Border { Width = Math.Round(picture.Width * fit), Height = Math.Round(picture.Height * fit), CornerRadius = new CornerRadius(6), Background = new ImageBrush(picture) { Stretch = Stretch.Fill } };
            RenderOptions.SetBitmapScalingMode(holder.Child, BitmapScalingMode.HighQuality);
            return;
        }
        // Belum pernah terlihat sejak Lekuk berjalan, misalnya jendela yang sudah diperkecil sejak awal.
        var icon = new Image { Width = 40, Height = 40, Source = _icon, Tag = "ikon" };
        var empty = new Border { CornerRadius = new CornerRadius(6), Child = icon };
        empty.SetResourceReference(Border.BackgroundProperty, "Soft");
        holder.Child = empty;
    }

    private async void LoadIcon(DockTile tile)
    {
        var app = tile.Running!.App;
        var icon = await DockIcons.GetAsync(tile.Pin?.Target ?? app.Target, tile.Title, tile.Pin?.Icon ?? "", _app.Settings.Current.DockIconFolder, 80) ?? (app.Path.Length > 0 ? await IconLoader.GetAsync(app.Path, 80, true) : null);
        if (_shown?.Tile != tile) return;
        _icon = icon;
        foreach (var image in Icons(_panel).ToList()) image.Source = icon;

        static IEnumerable<Image> Icons(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is Image { Tag: "ikon" } image) yield return image;
                foreach (var deeper in Icons(child)) yield return deeper;
            }
        }
    }

    private void Locate()
    {
        if (_shown is not { } at || _view is null) return;
        _panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _panel.DesiredSize;
        (_view.Width, _view.Height) = (Math.Ceiling(size.Width), Math.Ceiling(size.Height));
        var (left, top) = at.Dock.Above(at.Tile, _view.Width, _view.Height, Side);
        OverlayWindow.Move(_hwnd, left, top);
    }

    public void Dispose()
    {
        _wait.Stop();
        _host.Pictures.Changed -= Paint;
        (_next, _shown) = (null, null);
        _view?.Close();
        _view = null;
    }
}
