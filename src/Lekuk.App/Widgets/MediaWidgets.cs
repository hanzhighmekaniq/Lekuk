using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Widgets;
using Microsoft.Win32;

namespace Lekuk.App.Widgets;

/// <summary>Lagu yang diputar beserta tombolnya.</summary>
public sealed class MusicWidget : WidgetView
{
    private readonly ImageBrush _cover = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _title = Bold(15).Own(), _artist = Dim("", 13).Own(), _hint = Hint(T("Tidak ada lagu yang diputar"));
    private readonly Grid _body = new();
    private Button _previous = null!, _play = null!, _next = null!;

    public override NotchPage? Page => NotchPage.Music;

    protected override void Build()
    {
        double size = IsSmall ? 62 : 132;
        var picture = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(12), Background = _cover }.Drawn();
        var empty = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(12), Child = Make.Glyph("\uE8D6", 22) };
        empty.SetResourceReference(Border.BackgroundProperty, "Soft");
        var art = new Grid();
        art.Children.Add(empty);
        art.Children.Add(picture);
        _previous = Make.IconButton("\uE892", T("Sebelumnya"), () => _ = App.Media.Previous());
        _play = Make.IconButton("\uE768", T("Putar"), () => _ = App.Media.PlayPause());
        _next = Make.IconButton("\uE893", T("Berikutnya"), () => _ = App.Media.Next());
        if (IsSmall)
        {
            Margin = new Thickness(16);
            _body.Children.Add(At(art, HorizontalAlignment.Left, VerticalAlignment.Top));
            _body.Children.Add(At(_play, HorizontalAlignment.Right, VerticalAlignment.Top, 0, 14));
            _body.Children.Add(At(Stack(_title, _artist), HorizontalAlignment.Left, VerticalAlignment.Bottom));
        }
        else
        {
            _body.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            _body.ColumnDefinitions.Add(new());
            var side = Stack(_title, Inset(_artist, 0, 2), Inset(Line(_previous, Inset(_play, 4), Inset(_next, 4)), -8, 14));
            side.Margin = new Thickness(18, 0, 0, 0);
            SetColumn(side, 1);
            _title.FontSize = 16;
            _title.TextWrapping = TextWrapping.Wrap;
            _title.MaxHeight = 44;
            _body.Children.Add(art);
            _body.Children.Add(side);
        }
        _hint.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_body);
        Children.Add(_hint);
    }

    public override void Refresh()
    {
        var media = App.Media.Current;
        _body.Show(media is not null);
        _hint.Show(media is null);
        if (media is null) return;
        _cover.ImageSource = App.Media.Cover;
        _title.Text = media.Title;
        _artist.Text = media.Artist;
        MusicPage.ShowPlayState(_play, media.IsPlaying);
        (_previous.IsEnabled, _next.IsEnabled) = (media.CanPrevious, media.CanNext);
    }
}

/// <summary>Foto dari satu folder, berganti tiap 30 detik.</summary>
public sealed class GalleryWidget : WidgetView
{
    private static readonly string[] Types = [".jpg", ".jpeg", ".png", ".bmp", ".webp", ".heic", ".tif", ".tiff"];
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    private readonly Border _back = new Border { CornerRadius = new CornerRadius(22) }.Drawn(), _front = new Border { CornerRadius = new CornerRadius(22) }.Drawn();
    private readonly TextBlock _hint = Hint("");
    private string[]? _files;
    private int _index = -1;
    private DateTime _changed;
    private bool _busy;

    public override bool CanConfigure => true;

    protected override void Build()
    {
        Margin = default;
        _hint.Margin = new Thickness(18);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_hint);
        Children.Add(_back);
        Children.Add(_front);
        _hint.Text = Widget.Folder.Length == 0 ? T("Klik untuk memilih folder foto.") : "";
    }

    public override void Refresh()
    {
        if (Widget.Folder.Length > 0 && !_busy && (_files is null || _files.Length > 1 && DateTime.Now - _changed > Interval)) _ = NextAsync();
    }

    public override bool OnTap()
    {
        if (_files is { Length: > 0 }) _ = NextAsync();
        else if (Window.GetWindow(this) is { } window) Configure(window);
        return true;
    }

    public override void Configure(Window owner)
    {
        var dialog = new OpenFolderDialog { Title = T("Folder foto") };
        if (dialog.ShowDialog() == true) WidgetHost.Change(App, Widget.Id, w => w with { Folder = dialog.FolderName });
    }

    private async Task NextAsync()
    {
        if (_busy) return;
        _busy = true;
        _changed = DateTime.Now;
        string folder = Widget.Folder;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (width, height) = WidgetGrid.Size(Widget.Size);
        // Foto tegak yang memenuhi kotak lebar perlu lebih banyak piksel.
        int pixels = (int)(Math.Max(width, height) * scale * 1.35);
        var picture = await Painter.Run(() =>
        {
            _files ??= Find(folder);
            for (int tries = 0; tries < Math.Min(8, _files.Length); tries++) // berkas rusak dilewati
            {
                _index = (_index + 1) % _files.Length;
                try { if (Images.DecodeFile(_files[_index], pixels) is { } image) return image; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return null;
        });
        _busy = false;
        _hint.Text = picture is null ? T("Tidak ada foto di folder ini.") : "";
        if (picture is null) return;
        _back.Background = SystemParameters.ClientAreaAnimation ? _front.Background : null;
        var current = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
        _front.Background = current;
        if (!SystemParameters.ClientAreaAnimation) return;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500));
        Timeline.SetDesiredFrameRate(fade, 30);
        fade.FillBehavior = FillBehavior.Stop;
        fade.Completed += (_, _) => { if (_front.Background == current) _back.Background = null; };
        _front.BeginAnimation(OpacityProperty, fade);
    }

    private static string[] Find(string folder)
    {
        try
        {
            var files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
                .Where(f => Types.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).Take(3000).ToArray();
            Random.Shared.Shuffle(files);
            return files;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }
}
