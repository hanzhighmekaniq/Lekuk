using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Time;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Widgets;

/// <summary>Jam, tanggal, dan baterai dalam satu kartu.</summary>
public sealed class OverviewWidget : WidgetView
{
    private readonly RingGauge _ring = new() { Width = 96, Height = 96 };
    private readonly TextBlock _percent = Bold(22), _date = Dim("", 14.5), _power = Dim("", 12.5);
    private TextBlock _clock = null!;

    public override NotchPage? Page => NotchPage.Home;

    protected override void Build()
    {
        _clock = Digits(IsSmall ? 46 : 58);
        _clock.Margin = new Thickness(-2, 0, 0, 0);
        _date.TextWrapping = TextWrapping.Wrap;
        if (IsSmall)
        {
            Children.Add(At(Stack(_clock, Inset(_date, 0, 2)), HorizontalAlignment.Left, VerticalAlignment.Top));
            Children.Add(At(_power, HorizontalAlignment.Left, VerticalAlignment.Bottom));
            return;
        }
        var center = Stack(_percent, _power);
        _percent.HorizontalAlignment = _power.HorizontalAlignment = HorizontalAlignment.Center;
        var gauge = new Grid { Width = 96 };
        gauge.Children.Add(_ring);
        gauge.Children.Add(center);
        Columns(196, Stack(_clock, Inset(_date, 0, 4)), At(gauge, HorizontalAlignment.Right, VerticalAlignment.Center));
    }

    public override void Refresh()
    {
        var now = DateTime.Now;
        var power = App.Stats.Power;
        _clock.Text = now.ToString("HH.mm", Culture);
        _date.Text = now.ToString(IsSmall ? "ddd, d MMM" : "dddd, d MMMM", Culture);
        _percent.Text = power.Percent is int p ? $"{p}%" : "–";
        _power.Text = power.Percent is null ? T("Tanpa baterai") : IsSmall ? T(power.PluggedIn ? "{0}% mengisi daya" : "Baterai {0}%", power.Percent) : power.PluggedIn ? T("mengisi") : T("baterai");
        _ring.Set((power.Percent ?? 0) / 100.0, power is { Percent: <= 20, PluggedIn: false } ? Theme.Red : Paint("Accent"), Paint("Track"));
    }
}

/// <summary>Jam besar langsung di atas wallpaper, tanpa kartu.</summary>
public sealed class ClockWidget : WidgetView
{
    private readonly TextBlock _clock = Digits(100), _date = Bold(17);

    public override NotchPage? Page => NotchPage.Timer;
    public override bool HasSurface => false;

    protected override void Build()
    {
        Margin = new Thickness(4);
        _clock.Foreground = _date.Foreground = Brushes.White; // wallpaper bisa berwarna apa saja; bayangannya yang menjaga keterbacaan
        _date.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(Stack(new Viewbox { Child = _clock, MaxHeight = IsLarge ? 150 : 108 }, _date));
        Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black };
    }

    public override void Refresh()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH.mm", Culture);
        _date.Text = now.ToString("dddd, d MMMM", Culture);
    }
}

/// <summary>Hari dan tanggal besar; versi lebar menambahkan agenda hari ini.</summary>
public sealed class DateWidget : WidgetView
{
    private readonly TextBlock _weekday = Bold(16), _day = Digits(74), _month = Dim("", 14);
    private readonly StackPanel _agenda = new() { VerticalAlignment = VerticalAlignment.Center };
    private string _built = "";

    public override NotchPage? Page => NotchPage.Calendar;

    protected override void Build()
    {
        _weekday.Tint("AccentText");
        _day.Margin = new Thickness(-4, -2, 0, -2);
        var date = Stack(_weekday, _day, _month);
        if (IsSmall) Children.Add(date);
        else Columns(124, date, _agenda);
    }

    public override void Refresh()
    {
        var now = DateTime.Now;
        _weekday.Text = now.ToString("dddd", Culture);
        _day.Text = $"{now.Day}";
        _month.Text = now.ToString("MMMM yyyy", Culture);
        if (IsSmall) return;
        AgendaList.Fill(App, _agenda, 3, false, now, ref _built);
    }
}

/// <summary>Acara dan tugas hari ini sebagai baris pendek.</summary>
internal static class AgendaList
{
    /// <param name="oneLine">Jam di kiri judul, bukan di bawahnya.</param>
    public static void Fill(AppServices app, StackPanel panel, int count, bool oneLine, DateTime now, ref string built)
    {
        app.Calendar.Ensure(now.Date, now.Date.AddDays(1));
        var items = app.Calendar.On(now.Date).Where(i => i.AllDay || i.End > now).Select(i => (Order: i.AllDay ? DateTime.MinValue : i.Start, i.Title, Time: i.AllDay ? T("Seharian") : TaskText.Clock(i.Start)))
            .Concat(app.Tasks.Book.Between(now.Date, now.Date.AddDays(1)).Where(t => t.Done is null && t.When is not null).Select(t => (Order: t.AllDay ? DateTime.MinValue : t.When!.Value, t.Title, Time: t.AllDay ? T("Tugas") : TaskText.Clock(t.When!.Value))))
            .OrderBy(x => x.Order).ToList();
        string key = $"{now:yyyyMMdd}|{count}|" + string.Join('|', items.Take(count + 1).Select(i => i.Time + i.Title));
        if (key == built) return;
        built = key;
        panel.Children.Clear();
        if (items.Count == 0) { panel.Children.Add(new TextBlock { Text = T("Tidak ada acara lagi hari ini"), FontSize = 13, TextWrapping = TextWrapping.Wrap }); ((TextBlock)panel.Children[0]).Tint("FgDim"); return; }
        foreach (var (_, title, time) in items.Take(count))
        {
            var name = new TextBlock { Text = title, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
            if (oneLine)
            {
                var at = Make.Text(time, "Dim", 13);
                at.Width = 62;
                var line = new DockPanel { Height = 23 };
                line.Children.Add(at);
                line.Children.Add(name);
                name.VerticalAlignment = VerticalAlignment.Center;
                panel.Children.Add(line);
                continue;
            }
            var row = new StackPanel { Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 7, 0, 0) };
            row.Children.Add(name);
            row.Children.Add(Make.Text(time, "Dim", 12));
            panel.Children.Add(row);
        }
        if (items.Count > count && !oneLine) panel.Children.Add(new TextBlock { Text = T("{0} lagi", items.Count - count), FontSize = 12, Margin = new Thickness(0, 6, 0, 0), Opacity = 0.7 });
    }
}

/// <summary>Jam di kota lain; versi lebar memuat sampai empat kota.</summary>
public sealed class WorldClockWidget : WidgetView
{
    private static readonly Place[] Defaults =
    [
        new("Tokyo", 35.68, 139.69, "Asia/Tokyo"), new("Makkah", 21.42, 39.83, "Asia/Riyadh"), new("London", 51.51, -0.13, "Europe/London"), new("New York", 40.71, -74.01, "America/New_York"),
    ];
    private readonly List<(Place City, TextBlock Time, TextBlock Note)> _rows = [];

    public override bool CanConfigure => true;

    private Place[] Cities => [.. (Widget.Cities.Length > 0 ? Widget.Cities : Defaults).Take(IsSmall ? 1 : 4)];

    protected override void Build()
    {
        if (IsSmall)
        {
            var (name, time, note) = (Bold(16, Cities[0].Name), Digits(46), Dim("", 13));
            time.Margin = new Thickness(-2, 4, 0, 4);
            Children.Add(Stack(name, time, note));
            _rows.Add((Cities[0], time, note));
            return;
        }
        Margin = new Thickness(18, 10, 18, 10);
        foreach (var city in Cities)
        {
            RowDefinitions.Add(new());
            var (time, note) = (Digits(21), Dim("", 12.5));
            var name = Bold(14.5, city.Name);
            name.MaxWidth = 130;
            var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(time, Dock.Right);
            row.Children.Add(time);
            row.Children.Add(name);
            row.Children.Add(Inset(note, 10, 1));
            SetRow(row, _rows.Count);
            Children.Add(row);
            _rows.Add((city, time, note));
        }
    }

    public override void Refresh()
    {
        var here = DateTimeOffset.Now;
        foreach (var (city, time, note) in _rows)
        {
            var there = TimeZoneInfo.ConvertTime(here, city.Zone());
            time.Text = there.ToString("HH.mm", Culture);
            double hours = (there.Offset - here.Offset).TotalHours;
            string day = (there.Date - here.Date).Days switch { 1 => T("besok"), -1 => T("kemarin"), _ => "" };
            string gap = hours == 0 ? T("sama dengan di sini") : T(hours > 0 ? "+{0} jam" : "{0} jam", Math.Round(hours, 2));
            note.Text = day.Length > 0 ? $"{gap}, {day}" : gap;
        }
    }

    public override void Configure(Window owner)
    {
        if (PlacePicker.Pick(App, owner) is not { } place) return;
        int most = IsSmall ? 1 : 4;
        // Kota baru menggantikan yang paling lama bila sudah penuh.
        WidgetHost.Change(App, Widget.Id, w => w with { Cities = [.. w.Cities.Where(c => c.Name != place.Name).Append(place).TakeLast(most)] });
    }
}

/// <summary>Timer, Pomodoro, atau stopwatch yang sedang berjalan.</summary>
public sealed class TimerWidget : WidgetView
{
    private readonly TextBlock _name = Dim("", 13), _time = Digits(46);
    private Button _toggle = null!, _reset = null!;

    public override NotchPage? Page => NotchPage.Timer;

    protected override void Build()
    {
        _toggle = Make.IconButton("\uE768", T("Mulai"), Toggle);
        _toggle.SetResourceReference(BackgroundProperty, "Soft");
        _reset = Make.IconButton("\uE72C", T("Ulang dari awal"), () => App.Timers.Change((s, _) => { if (IsPomodoro) s.Pomodoro.Reset(App.Timers.Plan); else if (IsWatch) s.Stopwatch.Reset(); else s.Timer.Reset(); }));
        _reset.Margin = new Thickness(6, 0, 0, 0);
        var main = new Grid();
        main.Children.Add(At(_name, HorizontalAlignment.Left, VerticalAlignment.Top));
        main.Children.Add(At(_time, HorizontalAlignment.Left, VerticalAlignment.Center, -2));
        main.Children.Add(At(Line(_toggle, _reset), HorizontalAlignment.Left, VerticalAlignment.Bottom, -2));
        if (IsSmall) { Children.Add(main); return; }
        var presets = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (int minutes in new[] { 5, 10, 25 })
        {
            var button = Make.Button(T("{0} menit", minutes), () => App.Timers.Change((s, t) => { s.Timer.Reset(); s.Timer.Length = TimeSpan.FromMinutes(minutes); s.Timer.Start(t); }));
            button.Margin = new Thickness(0, presets.Children.Count == 0 ? 0 : 7, 0, 0);
            presets.Children.Add(button);
        }
        Columns(188, main, presets);
    }

    private TimerState State => App.Timers.State;
    private bool IsPomodoro => !State.Timer.IsActive && State.Pomodoro.Clock.IsActive;
    private bool IsWatch => !State.Timer.IsActive && !State.Pomodoro.Clock.IsActive && State.Stopwatch.IsActive;

    private void Toggle() => App.Timers.Change((s, t) =>
    {
        if (IsWatch) { if (s.Stopwatch.IsRunning) s.Stopwatch.Pause(t); else s.Stopwatch.Start(t); return; }
        var clock = IsPomodoro ? s.Pomodoro.Clock : s.Timer;
        if (clock.IsRunning) clock.Pause(t); else clock.Start(t);
    });

    public override void Refresh()
    {
        var now = DateTimeOffset.Now;
        var clock = IsPomodoro ? State.Pomodoro.Clock : State.Timer;
        bool running = IsWatch ? State.Stopwatch.IsRunning : clock.IsRunning;
        _name.Text = IsPomodoro ? State.Pomodoro.Phase switch { PomodoroPhase.Focus => T("Fokus"), PomodoroPhase.ShortBreak => T("Jeda pendek"), _ => T("Jeda panjang") } : IsWatch ? "Stopwatch" : "Timer";
        _time.Text = IsWatch ? TimeText.Clock(State.Stopwatch.Elapsed(now)) : TimeText.Countdown(clock.IsActive ? clock.Remaining(now) : clock.Length);
        _time.FontSize = _time.Text.Length > 5 ? 34 : 46;
        _toggle.Content = running ? "\uE769" : "\uE768";
        string label = running ? T("Jeda") : T("Mulai");
        _toggle.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(_toggle, label);
        _reset.IsEnabled = IsWatch || clock.IsActive;
    }
}
