using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;

namespace Lekuk.App.Pages;

public partial class HomePage : PageView
{
    public HomePage(AppServices app) : base(app)
    {
        InitializeComponent();
        Previous.Click += (_, _) => _ = App.Media.Previous();
        Play.Click += (_, _) => _ = App.Media.PlayPause();
        Next.Click += (_, _) => _ = App.Media.Next();
        foreach (var (name, icon, target) in new[]
            { ("File", "\uE8B7", "explorer.exe"), ("Kalkulator", "\uE8EF", "calc.exe"), ("Windows", "\uE770", "ms-settings:") })
        {
            var button = new Button { Content = T(name), Tag = icon };
            button.SetResourceReference(StyleProperty, "Shortcut");
            button.Click += (_, _) => Shell.Open(target);
            Shortcuts.Children.Add(button);
        }
        App.Media.Changed += ShowMusic;
        ShowMusic();
    }

    public override void Refresh()
    {
        var now = DateTime.Now;
        Clock.Text = now.ToString("HH.mm", Culture);
        Date.Text = now.ToString("dddd, d MMMM yyyy", Culture);
    }

    private void ShowMusic()
    {
        var media = App.Media.Current;
        Music.Visibility = media is null ? Visibility.Collapsed : Visibility.Visible;
        Shortcuts.Visibility = media is null ? Visibility.Visible : Visibility.Collapsed;
        if (media is null) return;
        Cover.ImageSource = App.Media.Cover;
        Track.Text = media.Title;
        Artist.Text = media.Artist;
        MusicPage.ShowPlayState(Play, media.IsPlaying);
        Previous.IsEnabled = media.CanPrevious;
        Next.IsEnabled = media.CanNext;
    }
}
