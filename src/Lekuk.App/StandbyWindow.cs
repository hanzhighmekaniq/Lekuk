using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Desk;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

/// <summary>Menampilkan layar siaga saat komputer lama tidak disentuh, dan menutupnya begitu disentuh lagi.</summary>
public sealed class StandbyService : IDisposable
{
    private readonly AppServices _app;
    private readonly List<StandbyWindow> _windows = [];
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private TimeSpan _idle;
    private nint _before;

    public StandbyService(AppServices app)
    {
        _app = app;
        _app.Tick += Tick;
        _watch.Tick += (_, _) =>
        {
            var idle = IdleTime.Read();
            if (idle < _idle) Hide(); // mouse atau keyboard disentuh
            _idle = idle;
        };
        SystemEvents.SessionSwitch += OnSession;
    }

    public bool IsShown => _windows.Count > 0;

    /// <summary>Lekuk sendiri sedang dipakai, jadi jangan ditutup layar siaga.</summary>
    public Func<bool> IsBusy { get; set; } = () => false;

    private void Tick()
    {
        if (IsShown) { foreach (var window in _windows) window.Refresh(); return; }
        int minutes = _app.Settings.Current.StandbyMinutes;
        if (minutes > 0 && StandbyRule.IsDue(minutes, IdleTime.Read(), _app.IsFullscreen, IdleTime.IsScreenInUse(), IsBusy())) Show();
    }

    public async void Show()
    {
        if (IsShown) return;
        _before = OverlayWindow.Foreground();
        var main = DisplayInfo.Primary();
        foreach (var monitor in DisplayInfo.All())
        {
            var window = new StandbyWindow(_app, new(monitor.Left, monitor.Top, monitor.Width, monitor.Height), monitor == main);
            _windows.Add(window);
            window.Show();
        }
        await Task.Delay(400); // klik yang memulainya jangan langsung menutupnya
        if (!IsShown) return;
        _idle = IdleTime.Read();
        _watch.Start();
    }

    public void Hide()
    {
        _watch.Stop();
        if (!IsShown) return;
        bool active = _windows.Any(w => w.IsActive);
        foreach (var window in _windows) window.Close();
        _windows.Clear();
        if (active) OverlayWindow.Activate(_before);
    }

    private void OnSession(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) _watch.Dispatcher.BeginInvoke(Hide);
    }

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSession;
        Hide();
    }
}

/// <summary>Jam besar, cuaca, waktu ibadah, dan lagu di atas layar hitam.</summary>
public sealed class StandbyWindow : Window
{
    private readonly AppServices _app;
    private readonly Grid _content = new();
    private readonly TextBlock _clock = Text(340, 0xF2), _date = Text(38, 0xB0);
    private readonly WeatherIcon _sky = new() { Width = 64, Height = 64 };
    private readonly TextBlock _degrees = Text(54, 0xF2), _condition = Text(22, 0xF2), _place = Text(19, 0x98);
    private readonly TextBlock _prayer = Text(22, 0xF2), _prayerTime = Text(54, 0xF2), _prayerLeft = Text(19, 0x98);
    private readonly ImageBrush _cover = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _track = Text(22, 0xF2).Own(), _artist = Text(19, 0x98).Own();
    private readonly FrameworkElement _weatherPart, _prayerPart, _musicPart;
    private readonly StackPanel _day = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40, 0, 0) };
    private string _dayLook = "";

    public StandbyWindow(AppServices app, ScreenRect monitor, bool main)
    {
        _app = app;
        (Title, WindowStyle, ResizeMode, ShowInTaskbar, Topmost, Cursor, Background) = (T("Layar siaga"), WindowStyle.None, ResizeMode.NoResize, false, true, Cursors.None, Brushes.Black);
        (WindowStartupLocation, Left, Top, Width, Height) = (WindowStartupLocation.Manual, -32000, -32000, 10, 10);
        SetResourceReference(FontFamilyProperty, "TextFont");
        SourceInitialized += (_, _) => ScreenCapture.Cover(new WindowInteropHelper(this).Handle, monitor);

        _clock.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        _clock.FontWeight = FontWeights.SemiBold;
        (_clock.LineHeight, _clock.LineStackingStrategy) = (330, LineStackingStrategy.BlockLineHeight);
        _clock.HorizontalAlignment = _date.HorizontalAlignment = HorizontalAlignment.Center;
        _clock.MaxWidth = _date.MaxWidth = double.PositiveInfinity;
        _degrees.FontWeight = _prayerTime.FontWeight = FontWeights.SemiBold;
        _sky.VerticalAlignment = VerticalAlignment.Center;
        _weatherPart = Part(_sky, Stack(_degrees), Stack(_condition, _place));
        _prayerPart = Part(Stack(_prayerTime), Stack(_prayer, _prayerLeft));
        _musicPart = Part(new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(14), Background = _cover }.Drawn(), Stack(_track, _artist));
        if (main) Compose();
        Refresh();
    }

    private void Compose()
    {
        var clock = Stack(_date, _clock);
        clock.Margin = new Thickness(0, 0, 0, 150);
        var parts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var part in new[] { _weatherPart, _prayerPart, _musicPart }) parts.Children.Add(part);
        var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 56) };
        bottom.Children.Add(parts);
        bottom.Children.Add(_day);
        _content.Children.Add(clock);
        _content.Children.Add(bottom);
        (_content.Width, _content.Height) = (1600, 900);
        _content.Reads();
        // Ukurannya mengikuti layar, dari laptop kecil sampai monitor besar.
        var view = new Viewbox { Child = _content, Stretch = Stretch.Uniform };
        Content = view;
        view.Play(OpacityProperty, 1, 900, from: 0);
    }

    public void Refresh()
    {
        var s = _app.Settings.Current;
        var now = DateTime.Now;
        _clock.SetClock(now);
        _date.Text = Capital(Date(now, "dddd, d MMMM yyyy"));

        var weather = s.StandbyWeather ? _app.Weather.Report : null;
        if (s.StandbyWeather) _app.Weather.Ensure();
        _weatherPart.Show(weather is not null);
        if (weather is not null)
        {
            _sky.Set(weather.Sky, weather.IsDay);
            _degrees.Text = OpenMeteo.Degrees(weather.Temperature, s.Fahrenheit);
            _condition.Text = OpenMeteo.Describe(weather.Sky, weather.IsDay);
            _place.Text = weather.Place;
        }
        var at = _app.Prayer.Now;
        var next = s.StandbyPrayer && _app.Prayer.IsReady ? _app.Prayer.Next(at) : null;
        _prayerPart.Show(next is not null);
        _day.Show(next is not null);
        if (next is not null)
        {
            ShowDay(at, next);
            _prayer.Text = next.Name;
            _prayerTime.Text = PrayerService.Clock(next.At);
            _prayerLeft.Text = T("{0} lagi", PrayerService.Left(next.At - at));
        }
        var media = s.StandbyMusic ? _app.Media.Current : null;
        _musicPart.Show(media is { IsPlaying: true });
        if (media is not null) (_cover.ImageSource, _track.Text, _artist.Text) = (_app.Media.Cover, media.Title, media.Artist);

        // Redup di malam hari, dan bergeser sedikit tiap menit supaya tidak membekas di layar OLED.
        _content.Opacity = now.Hour is >= 22 or < 5 ? 0.55 : 1;
        _content.RenderTransform = new TranslateTransform(14 * Math.Sin(now.Minute * 0.9), 10 * Math.Cos(now.Minute * 1.3));
    }

    // Yang sudah lewat redup, yang berikutnya paling terang. Setelah jadwal terakhir hari ini, yang tampil jadwal besok.
    private void ShowDay(DateTimeOffset now, WorshipTime next)
    {
        var times = _app.Prayer.Day(DateOnly.FromDateTime(next.At.DateTime));
        string look = string.Join('|', times.Select(t => $"{t.Name}{PrayerService.Clock(t.At)}{t.At <= now}")) + next.Key;
        if (look == _dayLook) return;
        _dayLook = look;
        _day.Children.Clear();
        foreach (var time in times)
        {
            byte gray = time.At <= now ? (byte)0x5E : time.Key == next.Key ? (byte)0xF2 : (byte)0xA6;
            var (name, at) = (Text(18, gray), Text(25, gray));
            (name.Text, at.Text) = (time.Name, PrayerService.Clock(time.At));
            name.HorizontalAlignment = at.HorizontalAlignment = HorizontalAlignment.Center;
            at.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
            if (time.Key == next.Key) name.FontWeight = at.FontWeight = FontWeights.SemiBold;
            var cell = Stack(name, at);
            (cell.MinWidth, cell.Margin) = (92, new Thickness(12, 0, 12, 0));
            _day.Children.Add(cell);
        }
    }

    private static TextBlock Text(double size, byte gray) => new()
    {
        FontSize = size, Foreground = new SolidColorBrush(Color.FromRgb(gray, gray, gray)), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 330, VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    private static StackPanel Stack(params UIElement[] items)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var item in items) stack.Children.Add(item);
        return stack;
    }

    private static StackPanel Part(params FrameworkElement[] items)
    {
        var part = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(36, 0, 36, 0) };
        for (int i = 0; i < items.Length; i++)
        {
            if (i > 0) items[i].Margin = new Thickness(18, 0, 0, 0);
            part.Children.Add(items[i]);
        }
        return part;
    }
}
