using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Menu Mulai: sematan, semua aplikasi, dan pencarian. Bergaya klasik sebagai panel, atau laci selebar layar.</summary>
public sealed class StartWindow : Window
{
    /// <summary>Satu baris daftar; isinya baru dibuat saat terlihat.</summary>
    /// <param name="Name">Yang dibacakan pembaca layar untuk baris ini.</param>
    private sealed record Line(Func<FrameworkElement> Create, string Name = "") { public override string ToString() => Name; }

    private sealed class LineHost : Decorator
    {
        public LineHost() => DataContextChanged += (_, _) => Child = (DataContext as Line)?.Create();
    }

    private readonly AppServices _app;
    private readonly DockHost _host;
    private readonly DockPlate _plate = new();
    private readonly TextBox _box;
    private readonly SearchList _results;
    private readonly ListBox _list = new();
    private readonly ScrollViewer _found;
    private readonly Grid _root = new(), _body = new();
    private readonly DockPanel _foot = new() { Height = 56, LastChildFill = false, Margin = new Thickness(16, 0, 12, 0) };
    private readonly TranslateTransform _slide = new();
    private readonly ScaleTransform _zoom = new(1, 1);
    private KnownApp[] _apps = [];
    private nint _hwnd, _before;
    private MonitorBounds _monitor;
    private double _dpi = 1;
    private bool _drawer, _closing, _opening, _outside;
    private (string Name, byte[]? Picture)? _user;

    public StartWindow(AppServices app, DockHost host)
    {
        (_app, _host) = (app, host);
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = (T("Menu Mulai"), WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, UseLayoutRounding, WindowStartupLocation, Topmost) = (false, true, WindowStartupLocation.Manual, true);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        Resources["KeyboardMode"] = true;
        SetResourceReference(FontFamilyProperty, "TextFont");
        SetResourceReference(ForegroundProperty, "Fg");

        _box = new TextBox { FontSize = 15, Padding = new Thickness(14, 9, 14, 9), MaxLength = 200, Tag = T("Cari aplikasi, berkas, atau pengaturan") };
        AutomationProperties.SetName(_box, T("Cari aplikasi, berkas, atau pengaturan"));
        _results = new(app, 9) { Chosen = _ => Dismiss(false) };
        _found = new ScrollViewer { Content = _results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Visibility = Visibility.Collapsed };
        BuildList();

        var layout = new DockPanel().Reads();
        DockPanel.SetDock(_box, System.Windows.Controls.Dock.Top);
        DockPanel.SetDock(_foot, System.Windows.Controls.Dock.Bottom);
        layout.Children.Add(_box);
        layout.Children.Add(_foot);
        _body.Children.Add(_list);
        _body.Children.Add(_found);
        layout.Children.Add(_body);
        _root.RenderTransform = new TransformGroup { Children = { _zoom, _slide } };
        _root.RenderTransformOrigin = new Point(0.5, 0.5);
        _root.Children.Add(_plate);
        _root.Children.Add(layout);
        Content = _root;

        _box.TextChanged += (_, _) =>
        {
            _results.Search(_box.Text);
            bool searching = _box.Text.Trim().Length > 0;
            _found.Show(searching);
            _list.Show(!searching);
        };
        PreviewKeyDown += OnKey;
        PreviewTextInput += (_, e) =>
        {
            // Mengetik di mana saja langsung mencari.
            if (_box.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            e.Handled = true;
            _box.Focus();
            _box.Text += e.Text;
            _box.CaretIndex = _box.Text.Length;
        };
        // Kaki jendelanya ada sebelum daftarnya di susunan, tetapi urutan Tab mengikuti yang terlihat.
        KeyboardNavigation.SetTabIndex(_box, 0);
        KeyboardNavigation.SetTabIndex(_body, 1);
        KeyboardNavigation.SetTabIndex(_foot, 2);
        foreach (var part in new FrameworkElement[] { _body, _foot }) KeyboardNavigation.SetTabNavigation(part, KeyboardNavigationMode.Local);
        SourceInitialized += (_, _) => Guard.Keep(this, () => Dismiss(true));
        Deactivated += (_, _) => Dismiss(false);
        _app.Apps.Changed += () => { if (IsOpen) _ = LoadAsync(); };
        _app.Foreground.Changed += hwnd => { if (IsOpen && !Passive && hwnd != _hwnd && !_opening && Flyout.On(this) is null) Dismiss(false); };
        IsVisibleChanged += (_, _) => { if (IsVisible) InputManager.Current.PostProcessInput += OnAnyInput; else InputManager.Current.PostProcessInput -= OnAnyInput; };
        MouseLeftButtonUp += (_, e) => { if (_drawer && e.OriginalSource is not TextBlock) Dismiss(true); };
    }

    internal bool Passive { get; init; }
    public bool IsOpen => IsVisible && !_closing;
    internal string? TopDevice { get; private set; }
    private AppSettings Settings => _app.Settings.Current;

    private void BuildList()
    {
        _list.BorderThickness = default;
        _list.Background = Brushes.Transparent;
        _list.SetResourceReference(ForegroundProperty, "Fg");
        _list.Focusable = false;
        KeyboardNavigation.SetTabNavigation(_list, KeyboardNavigationMode.Continue);
        KeyboardNavigation.SetDirectionalNavigation(_list, KeyboardNavigationMode.Continue);
        VirtualizingPanel.SetIsVirtualizing(_list, true);
        VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel);
        ScrollViewer.SetCanContentScroll(_list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        _list.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(LineHost)) };
        // Barisnya bukan pilihan; yang bisa dipilih hanya tombol aplikasi di dalamnya.
        var plain = new Style(typeof(ListBoxItem));
        plain.Setters.Add(new Setter(FocusableProperty, false));
        plain.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }));
        _list.ItemContainerStyle = plain;
        var frame = new FrameworkElementFactory(typeof(ScrollViewer));
        frame.SetValue(FocusableProperty, false);
        frame.SetValue(ScrollViewer.CanContentScrollProperty, true);
        frame.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        frame.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        frame.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
        _list.Template = new ControlTemplate(typeof(ListBox)) { VisualTree = frame };
    }

    // ---- Membuka dan menutup ----

    public async Task OpenAsync(StartAnchor? anchor)
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        _before = OverlayWindow.Foreground();
        (_closing, _opening) = (false, true);
        _box.Text = "";
        _monitor = DisplayInfo.All().FirstOrDefault(m => m.Device == anchor?.Device) is { Width: > 0 } chosen ? chosen : DisplayInfo.AtCursor();
        // Menunya tampil dulu dengan daftar terakhir, supaya yang langsung diketik tidak masuk ke aplikasi lain.
        await DressAsync();
        if (Passive) await LoadAsync(); else Fill();
        TopDevice = anchor?.FromTop == true ? _monitor.Device : null;
        Place(anchor);
        Appear(anchor?.FromTop == true);
        Show();
        _list.ScrollIntoView(_list.Items.Count > 0 ? _list.Items[0] : null);
        if (Passive) return;
        if (!await TakeFocusAsync()) { _opening = false; Dismiss(false); return; }
        _opening = false;
        _ = LoadAsync();
        _ = _results.PrepareAsync();
    }

    /// <summary>Windows menolak memindahkan fokus selama aplikasi lain sedang membuka menunya; dicoba lagi setelah menunya tertutup.</summary>
    private async Task<bool> TakeFocusAsync()
    {
        for (int i = 0; i < 8; i++)
        {
            Activate();
            OverlayWindow.Activate(_hwnd);
            _box.Focus();
            if (OverlayWindow.Foreground() is var front && (front == _hwnd || front == 0)) return true;
            InputSender.Press(RawKeys.Unassigned);
            await Task.Delay(30);
        }
        return false;
    }

    // Klik di Dock, bar, atau notch tidak mengambil fokus dari menu ini. Menunya baru ditutup setelah kliknya selesai: bila yang diklik tombol Menu Mulai, tombol itu sendiri yang menutupnya.
    private void OnAnyInput(object sender, ProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is not MouseButtonEventArgs click) return;
        if (click.RoutedEvent == Mouse.PreviewMouseDownEvent) _outside = IsOpen && Mouse.DirectlyOver is DependencyObject over && GetWindow(over) is { } other && other != this;
        else if (_outside && (click.RoutedEvent == Mouse.MouseUpEvent || click.RoutedEvent == Mouse.PreviewMouseUpEvent && click.Handled))
        {
            _outside = false;
            if (!_opening) Dismiss(false);
        }
    }

    /// <param name="handBack">Fokus kembali ke jendela yang tadi dipakai.</param>
    public async void Dismiss(bool handBack)
    {
        if (!IsOpen || Passive) return;
        _closing = true;
        _results.Stop();
        if (handBack) AppWindows.HandBack(_before);
        _root.Play(OpacityProperty, 0, 110);
        await Task.Delay(Motion.Time(120));
        if (_closing) Hide();
    }

    private void Appear(bool fromTop)
    {
        var ease = new CubicEase();
        _root.Play(OpacityProperty, 1, 130, from: 0);
        _slide.Play(TranslateTransform.YProperty, 0, 190, ease, _drawer ? 0 : fromTop ? -12 : 14);
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) _zoom.Play(side, 1, 210, ease, _drawer ? 1.03 : 1);
    }

    private void Place(StartAnchor? anchor)
    {
        var s = Settings;
        _dpi = Passive ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        var area = DisplayInfo.WorkAreas().FirstOrDefault(a => a.Device == _monitor.Device);
        if (area.Scale == 0) area = new(_monitor.Device, _monitor.Left, _monitor.Top, _monitor.Width, _monitor.Height, _dpi, true);
        double wide = area.Width / _dpi, tall = area.Height / _dpi;
        if (_drawer)
        {
            (Width, Height) = (_monitor.Width / _dpi, _monitor.Height / _dpi);
            // Isinya di dalam area kerja; Dock dan bar atas tetap tampak di tepi.
            var layout = (DockPanel)_root.Children[1];
            double side = Math.Max(48, (Width - Columns * CellWidth) / 2);
            layout.Margin = new Thickness(side, (area.Top - _monitor.Top) / _dpi + 64, side, Math.Max(24, (_monitor.Top + _monitor.Height - area.Top - area.Height) / _dpi + 24));
            _plate.Move(new Rect(0, 0, Width, Height), new Rect(0, 0, Width, Height));
            _root.Margin = default;
            if (!Passive) OverlayWindow.Move(_hwnd, _monitor.Left, _monitor.Top);
            return;
        }
        ((DockPanel)_root.Children[1]).Margin = default;
        var (width, height) = Size(s.StartSize);
        // Jika bar tidak memesan ruang, menu tetap mulai di bawahnya.
        double inset = anchor?.FromTop == true ? Math.Max(0, s.BarHeight - (area.Top - _monitor.Top) / _dpi) : 0;
        height = Math.Min(height, tall - inset - 24);
        const double edge = 10, room = 16; // ruang untuk bayangan geser
        double center = s.StartPlace switch { StartPlace.Left => 0, StartPlace.Right => wide, StartPlace.Center => wide / 2, _ => anchor is { } at ? at.Center * _monitor.Width / _dpi - (area.Left - _monitor.Left) / _dpi : wide / 2 };
        double left = Math.Clamp(center - width / 2, edge, Math.Max(edge, wide - width - edge));
        // Tombol di bar atas ada di pojok; menunya rata kiri dengan tombolnya.
        if (anchor is { FromTop: true } && s.StartPlace == StartPlace.Auto) left = Math.Clamp(center - 24, edge, Math.Max(edge, wide - width - edge));
        double top = anchor?.FromTop == true ? edge + inset : tall - height - edge;
        (Width, Height) = (width, height + room);
        _root.Margin = anchor?.FromTop == true ? new Thickness(0, 0, 0, room) : new Thickness(0, room, 0, 0);
        double x = area.Left / _dpi + left, y = area.Top / _dpi + top - (anchor?.FromTop == true ? 0 : room);
        _plate.Move(new Rect(0, 0, width, height), new Rect(_monitor.Left / _dpi - x, _monitor.Top / _dpi - (area.Top / _dpi + top), _monitor.Width / _dpi, _monitor.Height / _dpi));
        if (!Passive) OverlayWindow.Move(_hwnd, (int)Math.Round(x * _dpi), (int)Math.Round(y * _dpi));
    }

    private static (double Width, double Height) Size(StartSize size) => size switch { StartSize.Small => (500, 560), StartSize.Large => (780, 740), _ => (620, 660) };

    private int Columns => _drawer ? Math.Clamp((int)(_monitor.Width / Math.Max(1, _dpi) * 0.82 / CellWidth), 5, 12) : Settings.StartSize switch { StartSize.Small => 5, StartSize.Large => 8, _ => 6 };
    private double CellWidth => _drawer ? 124 : (Size(Settings.StartSize).Width - 32) / Columns;

    // ---- Isi ----

    private async Task DressAsync()
    {
        var s = Settings;
        _drawer = s.StartStyle == StartStyle.Drawer;
        _monitor = _monitor.Width > 0 ? _monitor : DisplayInfo.Primary();
        _dpi = Passive ? VisualTreeHelper.GetDpi(this).DpiScaleX : DisplayInfo.ScaleOf(_monitor);
        Theme.Fill(Resources, s, s.DockTheme);
        bool light = Theme.IsLightFor(s.DockTheme);
        var glass = s.DockMaterial == DockMaterial.Glass ? await _host.Glass.GetAsync(_monitor, 100) : null;
        // Cukup pekat supaya puluhan nama aplikasi tetap mudah dibaca di atas wallpaper apa pun.
        _plate.Dress(glass, light, glass is null ? 100 : _drawer ? 62 : 80, _drawer ? 0 : 20, !_drawer);
        _box.Margin = _drawer ? new Thickness(0, 0, 0, 20) : new Thickness(16, 16, 16, 8);
        (_box.Width, _box.HorizontalAlignment) = _drawer ? (460, HorizontalAlignment.Center) : (double.NaN, HorizontalAlignment.Stretch);
        _found.Margin = _drawer ? new Thickness(Math.Max(0, (Columns * CellWidth - 620) / 2), 0, Math.Max(0, (Columns * CellWidth - 620) / 2), 0) : new Thickness(16, 0, 16, 0);
        _list.Margin = _drawer ? default : new Thickness(16, 0, 8, 0);
        _foot.Show(!_drawer);
    }

    private async Task LoadAsync()
    {
        IReadOnlyList<InstalledApp> apps;
        try { apps = await _app.Apps.GetAsync(); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException) { return; }
        var before = _apps;
        _apps = [.. apps.Where(a => !StartLayout.IsNoise(a.Name)).DistinctBy(a => (a.Name, a.Target)).Select(a => new KnownApp(a.Name, a.Target, a.Path)).OrderBy(a => StartLayout.Letter(a.Name) == "#" ? 0 : 1).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
        if (Passive || !before.AsSpan().SequenceEqual(_apps)) Fill();
        if (!_drawer) _ = FootAsync();
    }

    public void Fill()
    {
        var lines = new List<Line>();
        int columns = Columns;
        var pins = Settings.StartPins;
        lines.Add(Heading(T("Disematkan")));
        if (pins.Length == 0) lines.Add(new(() => { var note = Make.Text(T("Klik kanan aplikasi di bawah, lalu pilih Sematkan."), "Dim"); note.Margin = new Thickness(10, 2, 0, 10); return note; }));
        foreach (var part in pins.Chunk(columns)) lines.Add(new(() => Cells(part.Select(p => (new KnownApp(p.Name, p.Target), (DockItem?)p)))));
        lines.Add(Heading(T("Semua aplikasi")));
        if (_drawer) foreach (var part in _apps.Chunk(columns)) lines.Add(new(() => Cells(part.Select(a => (a, PinOf(a))))));
        else
        {
            int across = Settings.StartSize == StartSize.Large ? 3 : 2;
            foreach (var group in _apps.GroupBy(a => StartLayout.Letter(a.Name)))
            {
                string letter = group.Key;
                lines.Add(new(() => { var text = Make.Text(letter, "Strong", 13); text.Tint("AccentText"); text.Margin = new Thickness(12, 10, 0, 4); return text; }, letter));
                foreach (var part in group.Chunk(across)) lines.Add(new(() => Names(part, across)));
            }
        }
        _list.ItemsSource = lines;
    }

    private DockItem? PinOf(KnownApp app) => Settings.StartPins.FirstOrDefault(p => p.Target.Equals(app.Target, StringComparison.OrdinalIgnoreCase));

    private static Line Heading(string text) => new(() =>
    {
        var title = Make.Text(text, "Strong", 14);
        title.Margin = new Thickness(10, 10, 0, 6);
        return title;
    }, text);

    private UniformGrid Cells(IEnumerable<(KnownApp App, DockItem? Pin)> apps)
    {
        double icon = _drawer ? 56 : 36;
        var grid = new UniformGrid { Rows = 1, Columns = Columns, Width = Columns * CellWidth, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (app, pin) in apps)
        {
            var image = new Image { Width = icon, Height = icon };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Load(image, app, pin, icon);
            var name = new TextBlock { Text = app.Name, FontSize = _drawer ? 13 : 12, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, _drawer ? 9 : 7, 0, 0) };
            var cell = Button(new StackPanel { Children = { image, name } }, app, pin, "NotchButton");
            (cell.Height, cell.Padding, cell.HorizontalContentAlignment) = (_drawer ? 116 : 82, new Thickness(6, 0, 6, 0), HorizontalAlignment.Stretch);
            cell.ToolTip = name.Text.Length > 14 ? app.Name : null;
            grid.Children.Add(cell);
        }
        return grid;
    }

    private UniformGrid Names(KnownApp[] apps, int across)
    {
        var grid = new UniformGrid { Rows = 1, Columns = across };
        foreach (var app in apps)
        {
            var image = new Image { Width = 24, Height = 24, Margin = new Thickness(2, 0, 10, 0) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Load(image, app, null, 24);
            var line = new DockPanel { Children = { image, new TextBlock { Text = app.Name, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } };
            var row = Button(line, app, PinOf(app), "RowButton");
            row.Height = 38;
            grid.Children.Add(row);
        }
        return grid;
    }

    private async void Load(Image image, KnownApp app, DockItem? pin, double size) =>
        image.Source = await DockIcons.GetAsync(app.Target, app.Name, pin?.Icon ?? "", Settings.DockIconFolder, (int)Math.Ceiling(size * Math.Max(1.25, _dpi)));

    private Button Button(FrameworkElement content, KnownApp app, DockItem? pin, string style)
    {
        var button = Make.Clickable(content, () => { Dismiss(false); Shell.Open(app.Target, pin?.Arguments); }, style);
        AutomationProperties.SetName(button, app.Name);
        button.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(app); };
        button.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Apps && !(e.SystemKey == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)) return;
            e.Handled = true;
            Menu(app, button);
        };
        // Bisa diseret ke Dock untuk disematkan.
        Point? from = null;
        button.PreviewMouseLeftButtonDown += (_, e) => from = e.GetPosition(button);
        button.PreviewMouseLeftButtonUp += (_, _) => from = null;
        button.PreviewMouseMove += (_, e) =>
        {
            if (from is not { } start || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(button) - start).Length < 8) return;
            from = null;
            DragDrop.DoDragDrop(button, new DataObject(DockWindow.AppFormat, app.Name + "\n" + app.Target), DragDropEffects.Link);
        };
        return button;
    }

    /// <param name="beside">Dibuka lewat keyboard, jadi menunya di dekat tombol ini.</param>
    private void Menu(KnownApp app, Button? beside = null)
    {
        var menu = new Flyout(this, 244);
        menu.Title(app.Name);
        menu.Item("\uE8A7", T("Buka"), () => { Dismiss(false); Shell.Open(app.Target); });
        if (PinOf(app) is { } pin)
        {
            menu.Item("\uE77A", T("Lepas sematan"), () => Pins(pins => pins.Where(p => p.Target != pin.Target)));
            int at = Array.FindIndex(Settings.StartPins, p => p.Target == pin.Target);
            if (at > 0) menu.Item("\uE72B", T("Pindah ke depan"), () => Pins(pins => [pin, .. pins.Where(p => p.Target != pin.Target)]));
        }
        else menu.Item("\uE718", T("Sematkan"), () => Pins(pins => [.. pins, DockActions.PinOf(app)]));
        if (Settings.DockItems.All(i => i.Target != app.Target)) menu.Item("\uE90E", T("Sematkan di Dock"), () => _host.Actions.Pin(app));
        if (app.Path.Length > 0) menu.Item("\uE838", T("Buka lokasi berkas"), () => { Dismiss(false); Shell.Open("explorer.exe", $"/select,\"{app.Path}\""); });
        menu.Item("\uE74D", T("Copot aplikasi"), () => { Dismiss(false); Shell.Open("ms-settings:appsfeatures"); });
        if (beside is null) menu.OpenAtMouse(); else menu.OpenBeside(beside.TransformToAncestor(this).TransformBounds(new Rect(0, 0, beside.ActualWidth, beside.ActualHeight)), false);

        void Pins(Func<DockItem[], IEnumerable<DockItem>> change)
        {
            _app.Settings.Update(s => s.StartPins = [.. change(s.StartPins)]);
            Fill();
        }
    }

    private async Task FootAsync()
    {
        _user ??= Passive ? (T("Pengguna"), null) : await WindowsUser.ReadAsync();
        var (name, picture) = _user.Value;
        _foot.Children.Clear();
        var face = new Ellipse { Width = 30, Height = 30 };
        var letter = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (Images.Decode(picture, 64) is { } photo) face.Drawn().Fill = new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
        else { face.SetResourceReference(Shape.FillProperty, "Soft"); letter.Text = name.Length > 0 ? char.ToUpper(name[0]).ToString() : ""; }
        var person = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Grid { Children = { face, letter } }, new TextBlock { Text = name, FontSize = 13.5, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis } } };
        var account = Make.Clickable(person, () => { Dismiss(false); Shell.Open("ms-settings:yourinfo"); });
        account.Padding = new Thickness(6, 4, 10, 4);
        AutomationProperties.SetName(account, T("Akun {0}", name));
        _foot.Children.Add(account);
        Button power = null!;
        power = Side("\uE7E8", T("Daya"), () =>
        {
            var menu = new Flyout(this, 230);
            menu.Title(T("Daya"));
            PowerMenu.Fill(menu);
            menu.OpenBeside(power.TransformToAncestor(this).TransformBounds(new Rect(0, 0, power.ActualWidth, power.ActualHeight)), true);
        });
        Side("\uE713", T("Pengaturan Windows"), () => { Dismiss(false); Shell.Open("ms-settings:"); });
        Side("\uE896", T("Unduhan"), () => { Dismiss(false); Shell.Open(ShellPlaces.Downloads); });
        Side("\uE8A5", T("Dokumen"), () => { Dismiss(false); Shell.Open(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); });

        Button Side(string icon, string label, Action click)
        {
            var button = Make.IconButton(icon, label, click);
            (button.Width, button.Height, button.VerticalAlignment) = (38, 36, VerticalAlignment.Center);
            DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
            _foot.Children.Add(button);
            return button;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Flyout.On(this) is { } panel)
        {
            if (e.Key == Key.Escape) { e.Handled = true; panel.Close(); }
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_box.Text.Length > 0) _box.Text = ""; else Dismiss(true);
        }
        else if (_found.IsVisible) e.Handled = _box.IsKeyboardFocused && _results.OnKey(e.Key); // Enter pada tombol lain menekan tombol itu
        else if (e.Key == Key.Down && _box.IsKeyboardFocused)
        {
            e.Handled = true;
            _body.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    /// <summary>Untuk pemeriksa tampilan.</summary>
    internal void Search(string text) => _box.Text = text;
}
