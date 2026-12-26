using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App.Pages;

public partial class HomePage : PageView
{
    private const int NarrowShortcuts = 4, WideShortcuts = 9;
    private string _built = "";
    private double _tall;

    public HomePage(AppServices app) : base(app)
    {
        InitializeComponent();
        Previous.Click += (_, _) => _ = App.Media.Previous();
        Play.Click += (_, _) => _ = App.Media.PlayPause();
        Next.Click += (_, _) => _ = App.Media.Next();
        App.Media.Changed += ShowMusic;
        App.Settings.Changed += Build;
        App.Shelf.Changed += ShowClips;
        Build();
    }

    private bool IsWide => App.Settings.Current.HomeWide;

    public override double PageHeight => IsWide ? (App.Media.Current is null ? 208 : 236) + (Strip.Children.Count > 0 ? 62 : 0) : Foot.Visibility == Visibility.Visible ? 248 : 208;

    public override void Refresh()
    {
        var now = DateTime.Now;
        Clock.SetClock(now);
        Date.Text = Capital(L.Date(now, "dddd, d MMMM yyyy"));
    }

    private void Build()
    {
        var s = App.Settings.Current;
        string signature = $"{s.HomeWide}|{s.Accent}|{string.Join('|', s.Shortcuts.Select(x => x.Name + x.Target))}";
        if (signature == _built) return;
        _built = signature;
        Shortcuts.Children.Clear();
        Strip.Children.Clear();
        Mini.Children.Clear();
        foreach (var item in s.Shortcuts.Take(NarrowShortcuts)) Mini.Children.Add(Make.Shortcut(item, true));
        var panel = IsWide ? Strip : Shortcuts;
        foreach (var item in s.Shortcuts.Take(IsWide ? WideShortcuts : NarrowShortcuts)) panel.Children.Add(Make.Shortcut(item));
        ShowMusic();
        RequestResize();
    }

    private void ShowMusic()
    {
        var media = App.Media.Current;
        Music.Show(media is not null);
        Shortcuts.Show(media is null && !IsWide);
        Mini.Show(media is not null); // tempatnya dipakai lagu, jadi pindah ke bawah dalam ukuran kecil
        ShowClips();
        if (media is null) return;
        Cover.Source = App.Media.Cover;
        Track.Text = media.Title;
        Artist.Text = media.Artist;
        MusicPage.ShowPlayState(Play, media.IsPlaying);
        Previous.IsEnabled = media.CanPrevious;
        Next.IsEnabled = media.CanNext;
    }

    private void ShowClips()
    {
        Clips.Show(IsWide);
        bool foot = !IsWide && (App.Settings.Current.ClipboardEnabled || Mini.Visibility == Visibility.Visible);
        Foot.Show(foot);
        if (_tall != PageHeight) { _tall = PageHeight; RequestResize(); }
        bool playing = App.Media.Current is not null;
        (Side.MaxWidth, Side.HorizontalAlignment) = IsWide ? (400, HorizontalAlignment.Stretch) : (320, HorizontalAlignment.Right);
        if (!IsWide)
        {
            var last = App.Shelf.History.Items.FirstOrDefault();
            LastClip.Content = last is null ? null : ClipRow.Create(App, last, true);
            NoClip.Show(last is null);
            return;
        }
        Clips.Children.Clear();
        // Saat ada lagu, salinannya pindah ke bawah lagu itu dan cukup dua.
        Clips.Margin = new Thickness(-10, playing ? 8 : 0, 0, 0);
        if (!playing)
        {
            var heading = Make.Text(T("Terakhir disalin"));
            heading.Margin = new Thickness(10, 0, 0, 4);
            Clips.Children.Add(heading);
        }
        foreach (var item in App.Shelf.History.Items.Take(playing ? 2 : 3)) Clips.Children.Add(ClipRow.Create(App, item, true));
        if (App.Shelf.History.Items.Any()) return;
        var empty = Make.Text(T("Teks yang Anda salin akan muncul di sini."), "Dim");
        empty.TextWrapping = TextWrapping.Wrap;
        empty.Margin = new Thickness(10, 6, 0, 0);
        empty.Tint("FgFaint");
        Clips.Children.Add(empty);
    }
}
