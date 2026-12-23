using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.App.Ui;
using Lekuk.Core.Desk;
using Lekuk.Core.Shelf;
using Lekuk.Core.Time;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Pratinjau berkas dengan Spasi di File Explorer dan desktop, atau dari rak.</summary>
public sealed class PreviewService
{
    private readonly AppServices _app;
    private PreviewWindow? _window;
    private bool _spaceHeld;
    private DateTime _typed;

    public PreviewService(AppServices app)
    {
        _app = app;
        app.Input.Key += OnKey;
        app.Foreground.Changed += hwnd => { if (_window is { IsPassive: true } && !ExplorerSelection.IsExplorer(hwnd)) Close(); };
    }

    /// <summary>Membuka pratinjau sebagai jendela biasa yang tertutup sendiri saat ditinggalkan.</summary>
    public void Show(string path) => Open(path, false);

    public void Close()
    {
        var window = _window;
        _window = null;
        window?.Close();
    }

    private void Open(string path, bool passive)
    {
        Close();
        var window = _window = new(_app, passive);
        window.Closed += (_, _) => { if (_window == window) _window = null; };
        _ = window.ShowAsync(path);
    }

    private async void OnKey(int key, bool down)
    {
        if (key == RawKeys.Space)
        {
            bool repeat = _spaceHeld && down;
            _spaceHeld = down;
            // Spasi di tengah ketikan cepat adalah bagian dari pencarian nama berkas di Explorer.
            if (!down || repeat || RawKeys.HasModifier() || DateTime.Now - _typed < TimeSpan.FromSeconds(1) || !ExplorerSelection.IsListFocused()) return;
            if (_window is not null) { Close(); return; }
            if (await ExplorerSelection.GetAsync() is { } path) Open(path, true);
        }
        else if (key is >= RawKeys.PageUp and <= RawKeys.Down)
        {
            if (down || _window is not { IsPassive: true } || !ExplorerSelection.IsListFocused()) return;
            await Task.Delay(60); // Explorer memindahkan pilihannya sesaat setelah tombol ditekan
            if (await ExplorerSelection.GetAsync() is { } path && _window is { } window && path != window.File) await window.ShowAsync(path);
        }
        else if (down && key == RawKeys.Escape) { if (_window is { IsPassive: true }) Close(); }
        else if (down && key is not (0x10 or 0x11 or 0x12 or 0x5B or 0x5C)) _typed = DateTime.Now;
    }
}

public sealed class PreviewWindow : Window
{
    private const double Head = 50;
    private const int MaxText = 200_000;
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    private readonly AppServices _app;
    private readonly Border _host = new() { ClipToBounds = true };
    private readonly Image _icon = new() { Width = 20, Height = 20, Margin = new Thickness(16, 0, 10, 0) };
    private readonly TextBlock _name = Make.Text("", "Strong", 14), _detail = Make.Text("", "Dim", 12.5);
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private MediaElement? _media;
    private (double Width, double Height) _size = (460, 230);
    private WorkArea _area;
    private int _version;

    /// <param name="passive">Tidak mengambil fokus, supaya panah di Explorer tetap memindahkan pilihan.</param>
    public PreviewWindow(AppServices app, bool passive)
    {
        (_app, IsPassive) = (app, passive);
        (Title, WindowStyle, ResizeMode, ShowInTaskbar, Topmost, ShowActivated, UseLayoutRounding) = (T("Pratinjau"), WindowStyle.None, ResizeMode.NoResize, false, true, !passive, true);
        (WindowStartupLocation, Left, Top) = (WindowStartupLocation.Manual, -32000, -32000);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Lekuk;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(BackgroundProperty, "Panel");
        SetResourceReference(ForegroundProperty, "Fg");
        SetResourceReference(FontFamilyProperty, "TextFont");

        var head = new DockPanel { Height = Head };
        var close = Make.IconButton("\uE711", T("Tutup"), Close);
        var shelf = Make.IconButton("\uE8C8", T("Taruh di rak"), () => { if (File is { } path) _app.Shelf.AddFiles([path]); });
        var open = Make.Button(T("Buka"), () => { string? path = File; Close(); if (path is not null) Shell.Open(path); });
        close.Margin = new Thickness(4, 0, 10, 0);
        shelf.Margin = new Thickness(8, 0, 0, 0);
        foreach (var button in new[] { close, shelf, open }) { DockPanel.SetDock(button, Dock.Right); button.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(button); }
        head.Children.Add(_icon);
        DockPanel.SetDock(_detail, Dock.Right);
        _detail.Margin = new Thickness(12, 0, 14, 0);
        head.Children.Add(_detail);
        head.Children.Add(_name);
        head.MouseLeftButtonDown += (_, _) => DragMove();
        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(_host);
        Content = root;

        SourceInitialized += (_, _) =>
        {
            OverlayWindow.RoundCorners(Handle);
            if (IsPassive) OverlayWindow.MakeOverlay(Handle);
        };
        KeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Space) { e.Handled = true; Close(); } };
        Deactivated += (_, _) => { if (!IsPassive && IsLoaded) Dispatcher.BeginInvoke(Close); };
        Closed += (_, _) => Leave();
    }

    public bool IsPassive { get; }
    /// <summary>Tempat tetap di luar layar, untuk pemeriksa tampilan.</summary>
    internal (int X, int Y)? Fixed { get; init; }
    public string? File { get; private set; }
    private nint Handle => new WindowInteropHelper(this).Handle;

    public async Task ShowAsync(string path)
    {
        int version = ++_version;
        Leave();
        File = path = System.IO.Path.GetFullPath(path); // Shell menolak garis miring biasa
        string cursor = DisplayInfo.AtCursor().Device;
        var areas = DisplayInfo.WorkAreas();
        _area = areas.FirstOrDefault(a => a.Device == cursor) is { Scale: > 0 } area ? area : areas[0];
        _name.Text = FileShelf.DisplayName(path);
        _icon.Source = null;
        Make.LoadIcon(_icon, path, 40);

        (FrameworkElement View, double Width, double Height, string Detail) content;
        try { content = await CreateAsync(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ScriptException or NotSupportedException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            content = await CardAsync(path, ex is UnauthorizedAccessException ? T("Berkas ini tidak boleh dibaca oleh akun Anda.") : T("Isinya tidak bisa ditampilkan."));
        }
        if (version != _version) return; // pilihan sudah berpindah lagi
        _host.Child = content.View;
        _detail.Text = content.Detail;
        Place(content.Width, content.Height);
        if (IsVisible) return;
        if (SystemParameters.ClientAreaAnimation) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        Show();
        Place(content.Width, content.Height);
        if (!IsPassive) Activate();
    }

    private double MaxW => _area.Width / _area.Scale * 0.78;
    private double MaxH => _area.Height / _area.Scale * 0.84 - Head;

    private void Place(double width, double height)
    {
        _size = (Math.Clamp(width, 380, MaxW), Math.Clamp(height, 120, MaxH));
        (Width, Height) = (_size.Width, _size.Height + Head);
        if (Handle == 0) return;
        if (Fixed is { } at) { OverlayWindow.Move(Handle, at.X, at.Y); return; }
        OverlayWindow.Move(Handle, _area.Left + (int)((_area.Width - Width * _area.Scale) / 2), _area.Top + (int)((_area.Height - Height * _area.Scale) / 2));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(() => Place(_size.Width, _size.Height));
    }

    private void Leave()
    {
        _clock.Stop();
        _media?.Close();
        _media = null;
        _host.Child = null;
    }

    private async Task<(FrameworkElement, double, double, string)> CreateAsync(string path)
    {
        if (Directory.Exists(path)) return await FolderAsync(path);
        var info = new FileInfo(path);
        // Berkas OneDrive yang belum diunduh: membacanya akan mengunduh diam-diam.
        if (((int)info.Attributes & 0x400000) != 0) return await CardAsync(path, T("Berkas ini masih di cloud. Buka untuk mengunduhnya."));
        var kind = Previews.Kind(path);
        if (kind == PreviewKind.Other && info.Length > 0 && await Task.Run(() => TextFile.LooksText(ReadStart(path, 4096)))) kind = PreviewKind.Text;
        return kind switch
        {
            PreviewKind.Image when info.Length < 150_000_000 => await ImageAsync(path, info) ?? await CardAsync(path),
            PreviewKind.Text => await TextAsync(path, info),
            PreviewKind.Document => await DocumentAsync(path, info),
            PreviewKind.Pdf => await PdfAsync(path, info),
            PreviewKind.Media => Media(path, info),
            PreviewKind.Archive => await ArchiveAsync(path, info),
            _ => await CardAsync(path),
        };
    }

    private async Task<(FrameworkElement, double, double, string)?> ImageAsync(string path, FileInfo info)
    {
        double scale = _area.Scale, maxW = MaxW, maxH = MaxH;
        var found = await Painter.Run(() =>
        {
            var bytes = System.IO.File.ReadAllBytes(path);
            if (Images.Measure(bytes) is not { } size) return default;
            double fit = Math.Min(1, Math.Min(maxW * scale / size.Width, maxH * scale / size.Height));
            return (Image: Images.Decode(bytes, Math.Max(1, (int)(size.Width * fit))), Size: size, Fit: fit);
        });
        if (found.Image is null) return null;
        var view = new Image { Source = found.Image, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0) };
        return (view, found.Size.Width * found.Fit / scale, found.Size.Height * found.Fit / scale, $"{found.Size.Width} × {found.Size.Height}  ·  {Previews.Size(info.Length)}");
    }

    private async Task<(FrameworkElement, double, double, string)> TextAsync(string path, FileInfo info)
    {
        string text = await Task.Run(() => TextFile.Decode(ReadStart(path, MaxText), info.Length > MaxText));
        string detail = Previews.Size(info.Length) + (info.Length > MaxText ? "  ·  " + T("bagian awalnya saja") : "");
        if (System.IO.Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase) && text.Length < 60_000) return (Markdown(text), 760, MaxH, detail);
        return (Lines(text, Previews.IsProse(path)), Previews.IsProse(path) ? 700 : 860, MaxH, detail);
    }

    private async Task<(FrameworkElement, double, double, string)> DocumentAsync(string path, FileInfo info)
    {
        string text = await Task.Run(() => { using var stream = Open(path); return ScriptReader.Read(path, stream); });
        return (Lines(text, true), 700, MaxH, $"{T("{0} kata", ScriptReader.Words(text).ToString("N0", Culture))}  ·  {Previews.Size(info.Length)}");
    }

    private static TextBox Lines(string text, bool prose)
    {
        var box = new TextBox
        {
            Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, AcceptsReturn = true, FontSize = prose ? 15 : 13, Padding = new Thickness(22, 6, 14, 18),
            TextWrapping = prose ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = prose ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
        };
        if (!prose) box.FontFamily = Mono;
        return box;
    }

    private ScrollViewer Markdown(string text)
    {
        var view = new MarkdownView(_app.Shelf.Copy) { Margin = new Thickness(26, 8, 26, 24) };
        view.Update(text);
        return new() { Content = view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private async Task<(FrameworkElement, double, double, string)> PdfAsync(string path, FileInfo info)
    {
        var pdf = await PdfPages.OpenAsync(path);
        double width = Math.Min(780, MaxW), page = width - 40, scale = _area.Scale;
        double first = pdf.Ratio(0);
        var stack = new StackPanel { Margin = new Thickness(20, 0, 20, 20) };
        var pages = new List<Border>();
        for (int i = 0; i < pdf.Count; i++)
        {
            var sheet = new Border { Background = Brushes.White, Height = page * (pdf.Count <= 200 ? pdf.Ratio(i) : first), Margin = new Thickness(0, i == 0 ? 0 : 12, 0, 0) };
            pages.Add(sheet);
            stack.Children.Add(sheet);
        }
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var asked = new HashSet<int>();
        scroll.ScrollChanged += (_, _) => Load();
        scroll.Loaded += (_, _) => Load();
        return (scroll, width, MaxH, $"{T("{0} halaman", pdf.Count)}  ·  {Previews.Size(info.Length)}");

        // Hanya halaman yang terlihat dan satu sesudahnya yang digambar.
        async void Load()
        {
            double top = 0;
            for (int i = 0; i < pages.Count; i++)
            {
                double bottom = top + pages[i].Height + 12;
                if (bottom > scroll.VerticalOffset && top < scroll.VerticalOffset + scroll.ViewportHeight * 2 && asked.Add(i))
                {
                    var target = pages[i];
                    try { var bytes = await pdf.RenderAsync(i, (int)(page * scale)); target.Background = new ImageBrush(Images.Decode(bytes, (int)(page * scale))); }
                    catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
                }
                top = bottom;
            }
        }
    }

    private (FrameworkElement, double, double, string) Media(string path, FileInfo info)
    {
        bool video = Previews.IsVideo(path);
        var media = _media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Source = new Uri(path), Volume = 0.6 };
        bool playing = true, dragging = false, setting = false;
        Button toggle = null!;
        toggle = Make.IconButton("\uE769", T("Jeda"), () =>
        {
            playing = !playing;
            if (playing) { if (media.NaturalDuration.HasTimeSpan && media.Position >= media.NaturalDuration.TimeSpan) media.Position = TimeSpan.Zero; media.Play(); } else media.Pause();
            ShowToggle();
        });
        var time = Make.Text("", "Dim", 12.5);
        time.Margin = new Thickness(12, 0, 4, 0);
        var seek = new Slider { Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(seek, T("Posisi"));
        seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => dragging = true));
        seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { dragging = false; media.Position = TimeSpan.FromSeconds(seek.Value); }));
        seek.ValueChanged += (_, _) => { if (!setting && !dragging) media.Position = TimeSpan.FromSeconds(seek.Value); };
        var bar = new DockPanel { Margin = new Thickness(14, 8, 14, 12), Height = 32 };
        DockPanel.SetDock(time, Dock.Right);
        bar.Children.Add(toggle);
        bar.Children.Add(time);
        bar.Children.Add(seek);
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        if (video) root.Children.Add(media);
        else
        {
            var face = new Grid();
            var picture = new Image { Width = 96, Height = 96 };
            Make.LoadIcon(picture, path, 192);
            face.Children.Add(picture);
            face.Children.Add(media);
            root.Children.Add(face);
        }
        string size = Previews.Size(info.Length);
        media.MediaOpened += (_, _) =>
        {
            if (media.NaturalDuration.HasTimeSpan) seek.Maximum = media.NaturalDuration.TimeSpan.TotalSeconds;
            if (video && media.NaturalVideoWidth > 0)
            {
                double fit = Math.Min(1, Math.Min(MaxW / media.NaturalVideoWidth, (MaxH - 52) / media.NaturalVideoHeight));
                Place(media.NaturalVideoWidth * fit, media.NaturalVideoHeight * fit + 52);
                _detail.Text = $"{media.NaturalVideoWidth} × {media.NaturalVideoHeight}  ·  {size}";
            }
        };
        media.MediaEnded += (_, _) => { playing = false; ShowToggle(); };
        media.MediaFailed += async (_, _) => { if (_media != media) return; var card = await CardAsync(path, T("Windows tidak punya pemutar untuk format ini.")); Leave(); _host.Child = card.Item1; Place(card.Item2, card.Item3); };
        EventHandler tick = (_, _) =>
        {
            if (_media != media || dragging) return;
            setting = true;
            seek.Value = media.Position.TotalSeconds;
            setting = false;
            time.Text = media.NaturalDuration.HasTimeSpan ? $"{TimeText.Clock(media.Position)} / {TimeText.Clock(media.NaturalDuration.TimeSpan)}" : TimeText.Clock(media.Position);
        };
        _clock.Tick += tick;
        root.Unloaded += (_, _) => _clock.Tick -= tick;
        _clock.Start();
        media.Play();
        return (root, video ? 720 : 440, video ? 460 : 200, size);

        void ShowToggle()
        {
            string label = playing ? T("Jeda") : T("Putar");
            (toggle.Content, toggle.ToolTip) = (playing ? "\uE769" : "\uE768", label);
            System.Windows.Automation.AutomationProperties.SetName(toggle, label);
        }
    }

    private async Task<(FrameworkElement, double, double, string)> ArchiveAsync(string path, FileInfo info)
    {
        const int most = 400;
        var (count, lines) = await Task.Run(() =>
        {
            using var stream = Open(path);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            return (zip.Entries.Count(e => e.Name.Length > 0), zip.Entries.Where(e => e.Name.Length > 0).Take(most).Select(e => (Name: e.FullName, Size: Previews.Size(e.Length))).ToList());
        });
        var list = new StackPanel { Margin = new Thickness(22, 4, 22, 18) };
        foreach (var (name, size) in lines)
        {
            var row = new DockPanel { Height = 26 };
            var length = Make.Text(size, "Dim", 12.5);
            length.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(length, Dock.Right);
            row.Children.Add(length);
            row.Children.Add(new TextBlock { Text = name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            list.Children.Add(row);
        }
        if (count > most) list.Children.Add(Make.Text(T("dan {0} berkas lagi", count - most), "Dim", 12.5));
        return (new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 640, Math.Min(MaxH, lines.Count * 26 + 40), $"{T("{0} berkas", count)}  ·  {Previews.Size(info.Length)}");
    }

    private async Task<(FrameworkElement, double, double, string)> FolderAsync(string path)
    {
        var (items, bytes, all) = await Task.Run(() =>
        {
            var until = DateTime.Now.AddSeconds(1.5); // folder raksasa cukup dihitung sebagian
            long total = 0;
            bool complete = true;
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                total += file.Length;
                if (DateTime.Now > until) { complete = false; break; }
            }
            return (Directory.EnumerateFileSystemEntries(path).Take(100_000).Count(), total, complete);
        });
        return await CardAsync(path, T("{0} item", items.ToString("N0", Culture)), all ? Previews.Size(bytes) : T("lebih dari {0}", Previews.Size(bytes)));
    }

    /// <summary>Ikon besar dan keterangan, untuk berkas yang isinya tidak bisa ditampilkan.</summary>
    private async Task<(FrameworkElement, double, double, string)> CardAsync(string path, params string[] notes)
    {
        var picture = new Image { Width = 128, Height = 128, Margin = new Thickness(28, 0, 26, 0), Source = await IconLoader.GetAsync(path, 256) };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) };
        var info = new FileInfo(path);
        Add(await Task.Run(() => ShellIcons.TypeName(path)), true);
        foreach (string note in notes) Add(note);
        if (info.Exists) Add(Previews.Size(info.Length));
        if (Path.Exists(path) && System.IO.File.GetLastWriteTime(path) is var changed) Add(T("Diubah {0}", $"{changed.ToString("d MMMM yyyy", Culture)}, {L.Clock(changed)}"));
        var root = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        root.Children.Add(picture);
        root.Children.Add(text);
        return (root, 500, 184, "");

        void Add(string line, bool strong = false)
        {
            if (line.Length == 0) return;
            var block = Make.Text(line, strong ? "Strong" : "Dim", strong ? 15 : 13.5);
            (block.TextWrapping, block.TextTrimming, block.Margin) = (TextWrapping.Wrap, TextTrimming.None, new Thickness(0, text.Children.Count == 0 ? 0 : 4, 0, 0));
            text.Children.Add(block);
        }
    }

    private static byte[] ReadStart(string path, int most)
    {
        using var stream = Open(path);
        var bytes = new byte[Math.Min(most, stream.Length)];
        int read = stream.ReadAtLeast(bytes, bytes.Length, false);
        return read == bytes.Length ? bytes : bytes[..read];
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
