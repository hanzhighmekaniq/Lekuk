using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Pages;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Widgets;

/// <summary>Cuaca sekarang; versi lebar menambah jam berikutnya, versi besar menambah hari berikutnya.</summary>
public sealed class WeatherWidget : WidgetView
{
    private readonly WeatherIcon _icon = new() { Width = 40, Height = 40 };
    private readonly TextBlock _temperature = Digits(44), _condition = Bold(14), _place = Dim("", 12.5), _hint = Hint("");
    private readonly StackPanel _hours = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _days = new();
    private readonly Grid _body = new();
    private string _built = "";

    public override NotchPage? Page => NotchPage.Weather;

    protected override void Build()
    {
        if (IsSmall)
        {
            _body.Children.Add(At(_icon, HorizontalAlignment.Right, VerticalAlignment.Top));
            _body.Children.Add(At(_temperature, HorizontalAlignment.Left, VerticalAlignment.Top, -2, -4));
            _body.Children.Add(At(Stack(_condition, _place), HorizontalAlignment.Left, VerticalAlignment.Bottom));
            _condition.TextWrapping = TextWrapping.Wrap;
        }
        else
        {
            var now = Line(_icon, Inset(_temperature, 12, -4), Inset(Stack(_condition, _place), 14));
            _body.RowDefinitions.Add(new() { Height = GridLength.Auto });
            _body.RowDefinitions.Add(new() { Height = GridLength.Auto });
            _body.RowDefinitions.Add(new());
            SetRow(_hours, 1);
            SetRow(_days, 2);
            _hours.Margin = new Thickness(-6, 6, 0, 0);
            _days.Margin = new Thickness(0, 12, 0, 0);
            _condition.MaxWidth = 170;
            _body.Children.Add(now);
            _body.Children.Add(_hours);
            if (IsLarge) _body.Children.Add(_days);
        }
        _hint.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_body);
        Children.Add(_hint);
    }

    public override void Refresh()
    {
        App.Weather.Ensure();
        var report = App.Weather.Report;
        _body.Show(report is not null);
        _hint.Show(report is null);
        if (report is null)
        {
            _hint.Text = App.Weather.State switch { WeatherState.NoPlace => T("Klik untuk memilih kota."), WeatherState.Loading => T("Mengambil cuaca"), _ => T("Cuaca belum bisa diambil") };
            return;
        }
        var now = DateTimeOffset.Now;
        bool f = App.Settings.Current.Fahrenheit;
        string key = $"{report.At}|{report.LocalNow(now):yyyyMMddHH}|{f}|{Theme.IsLight}";
        if (key == _built) return;
        _built = key;
        _icon.Set(report.Sky, report.IsDay);
        _temperature.Text = OpenMeteo.Degrees(report.Temperature, f);
        _condition.Text = OpenMeteo.Describe(report.Sky, report.IsDay);
        _place.Text = report.Place;
        if (IsSmall) return;
        _hours.Children.Clear();
        foreach (var h in report.Upcoming(now).Skip(1).Take(6))
        {
            var cell = WeatherPage.Cell(TaskText.Clock(h.Time), h.Sky, h.IsDay, OpenMeteo.Degrees(h.Temperature, f), "", OpenMeteo.Describe(h.Sky, h.IsDay));
            cell.Width = 52;
            _hours.Children.Add(cell);
        }
        _days.Children.Clear();
        foreach (var d in report.Days.Where(d => d.Date > report.LocalNow(now).Date).Take(5))
        {
            var row = new DockPanel { Height = 32 };
            var range = Bold(13.5, $"{OpenMeteo.Degrees(d.Max, f)}  {OpenMeteo.Degrees(d.Min, f)}");
            var rain = Dim(d.Rain is >= 10 ? $"{d.Rain}%" : "", 12.5);
            (rain.Width, rain.TextAlignment, range.Width, range.TextAlignment) = (44, TextAlignment.Right, 76, TextAlignment.Right);
            DockPanel.SetDock(range, Dock.Right);
            DockPanel.SetDock(rain, Dock.Right);
            row.Children.Add(range);
            row.Children.Add(rain);
            row.Children.Add(new WeatherIcon(d.Sky, true, 20) { Margin = new Thickness(0, 0, 10, 0) });
            row.Children.Add(new TextBlock { Text = d.Date.ToString("dddd", Culture), FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
            _days.Children.Add(row);
        }
    }
}

/// <summary>Kemajuan minum hari ini dengan tombol tambah.</summary>
public sealed class WaterWidget : WidgetView
{
    private readonly RingGauge _ring = new();
    private readonly TextBlock _total = Bold(20), _goal = Dim("", 12.5), _left = Bold(16);
    private Button _add = null!, _undo = null!;

    public override NotchPage? Page => NotchPage.Water;

    protected override void Build()
    {
        double size = IsSmall ? 108 : 124;
        (_ring.Width, _ring.Height) = (size, size);
        var gauge = new Grid { Width = size, Height = size };
        gauge.Children.Add(_ring);
        _total.HorizontalAlignment = _goal.HorizontalAlignment = HorizontalAlignment.Center;
        gauge.Children.Add(Stack(_total, _goal));
        if (IsSmall)
        {
            Margin = new Thickness(14);
            Children.Add(At(gauge, HorizontalAlignment.Left, VerticalAlignment.Top));
            _add = Make.IconButton("\uE710", "", Add);
            (_add.Width, _add.Height) = (38, 38);
            Children.Add(At(_add, HorizontalAlignment.Right, VerticalAlignment.Bottom, 0, 0, -2, -2));
            _add.SetResourceReference(BackgroundProperty, "Soft");
            return;
        }
        _left.TextWrapping = TextWrapping.Wrap;
        _add = Make.Button("", Add, true);
        _undo = Make.IconButton("\uE7A7", T("Batalkan catatan terakhir"), () => { App.Water.Undo(); Refresh(); });
        Columns(124, gauge, Stack(_left, Inset(Line(_add, Inset(_undo, 6)), 0, 14)), 20);
    }

    private void Add() { App.Water.Add(App.Settings.Current.WaterGlass); Refresh(); }

    public override void Refresh()
    {
        var s = App.Settings.Current;
        _ring.Set(App.Water.Progress, Paint("Accent"), Paint("Track"));
        _total.Text = WaterBook.Volume(App.Water.Total);
        _goal.Text = T("dari {0}", WaterBook.Volume(s.WaterGoal));
        string label = T("Tambah {0}", WaterBook.Volume(s.WaterGlass));
        AutomationProperties.SetName(_add, label);
        if (IsSmall) { _add.ToolTip = label; return; }
        _add.Content = $"+ {WaterBook.Volume(s.WaterGlass)}";
        _undo.IsEnabled = App.Water.Total > 0;
        _left.Text = App.Water.Total >= s.WaterGoal ? T("Target hari ini tercapai") : T("Kurang {0} lagi", WaterBook.Volume(s.WaterGoal - App.Water.Total));
    }
}

/// <summary>Waktu ibadah berikutnya; versi lebar menampilkan jadwal sehari.</summary>
public sealed class PrayerWidget : WidgetView
{
    private readonly TextBlock _name = Bold(16), _time = Digits(46), _left = Dim("", 13), _hint = Hint("");
    private readonly StackPanel _body = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly System.Windows.Controls.Primitives.UniformGrid _times = new() { Rows = 1, Margin = new Thickness(-8, 12, -8, 0) };
    private string _built = "";

    public override NotchPage? Page => NotchPage.Prayer;

    protected override void Build()
    {
        if (IsSmall)
        {
            _body.Children.Add(_name);
            _body.Children.Add(Inset(_time, -2, 4, 0, 4));
            _body.Children.Add(_left);
        }
        else
        {
            _time.FontSize = 34;
            var head = new DockPanel();
            DockPanel.SetDock(_time, Dock.Right);
            head.Children.Add(_time);
            head.Children.Add(Stack(_name, _left));
            _body.Children.Add(head);
            _body.Children.Add(_times);
        }
        _hint.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_body);
        Children.Add(_hint);
    }

    public override void Refresh()
    {
        var now = App.Prayer.Now;
        var next = App.Prayer.IsReady ? App.Prayer.Next(now) : null;
        _body.Show(next is not null);
        _hint.Show(next is null);
        if (next is null) { _hint.Text = App.Prayer.IsReady ? T("Jadwal belum diisi.") : T("Klik untuk memilih kota."); return; }
        _name.Text = next.Name;
        _time.Text = PrayerService.Clock(next.At);
        _left.Text = T("{0} lagi", PrayerService.Left(next.At - now));
        if (IsSmall) return;
        string key = $"{next.Key}|{next.At}|{Theme.IsLight}";
        if (key == _built) return;
        _built = key;
        _times.Children.Clear();
        foreach (var time in App.Prayer.Day(DateOnly.FromDateTime(next.At.DateTime)).Where(t => t.Alerts).Take(6))
        {
            var (name, clock) = (Dim(time.Name, 12), Bold(14.5, PrayerService.Clock(time.At)));
            name.HorizontalAlignment = clock.HorizontalAlignment = HorizontalAlignment.Center;
            if (time.At <= now) clock.Tint("FgDim");
            var cell = new Border { Child = Stack(name, Inset(clock, 0, 1)), CornerRadius = new CornerRadius(10), Padding = new Thickness(2, 6, 2, 7) };
            if (time.Key == next.Key) cell.SetResourceReference(Border.BackgroundProperty, "Soft");
            _times.Children.Add(cell);
        }
    }
}

/// <summary>Tugas yang belum selesai.</summary>
public sealed class TasksWidget : WidgetView
{
    private readonly StackPanel _list = new();
    private readonly TextBlock _count = Digits(44), _label = Dim("", 13);
    private string _built = "";

    public override NotchPage? Page => NotchPage.Tasks;

    protected override void Build()
    {
        if (IsSmall)
        {
            Children.Add(At(Line(_count, Inset(_label, 8, 10)), HorizontalAlignment.Left, VerticalAlignment.Top, -1, -6));
            Children.Add(At(_list, HorizontalAlignment.Stretch, VerticalAlignment.Bottom));
        }
        else
        {
            Margin = new Thickness(18, 12, 14, 10);
            Children.Add(_list);
        }
    }

    public override void Refresh()
    {
        var now = DateTime.Now;
        var open = App.Tasks.Book.Open.OrderBy(t => t.Group(now)).ToList();
        string key = $"{now:yyyyMMddHH}|{open.Count}|{App.Tasks.Book.DoneToday}|" + string.Join('|', open.Take(9).Select(t => $"{t.Id}{t.Title}{t.When}"));
        if (key == _built) return;
        _built = key;
        _count.Text = $"{open.Count}";
        _label.Text = open.Count == 0 ? T("semua beres") : T("tugas");
        _list.Children.Clear();
        if (IsSmall)
        {
            foreach (var task in open.Take(3)) _list.Children.Add(Inset(new TextBlock { Text = task.Title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, 0, 3));
            return;
        }
        var head = new DockPanel { Margin = new Thickness(0, 0, 4, 4) };
        var count = Dim(open.Count == 0 ? "" : T("{0} belum selesai", open.Count), 12.5);
        DockPanel.SetDock(count, Dock.Right);
        head.Children.Add(count);
        head.Children.Add(Bold(15, T("Tugas")));
        _list.Children.Add(head);
        if (open.Count == 0) _list.Children.Add(Inset(Hint(T("Semua beres. Klik untuk menambah tugas.")), 0, 6));
        foreach (var task in open.Take(IsLarge ? 9 : 3))
        {
            var check = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-5, 0, 5, 0) };
            check.SetResourceReference(StyleProperty, "RoundCheck");
            AutomationProperties.SetName(check, T("Selesaikan: {0}", task.Title));
            check.Click += (_, e) => { e.Handled = true; App.Tasks.Change((b, t) => b.SetDone(task.Id, true, t)); };
            var schedule = Dim(TaskText.Schedule(task, now), 12);
            (schedule.MaxWidth, schedule.Margin) = (130, new Thickness(10, 0, 4, 0));
            var row = new DockPanel { Height = 32 };
            DockPanel.SetDock(schedule, Dock.Right);
            row.Children.Add(check);
            row.Children.Add(schedule);
            row.Children.Add(new TextBlock { Text = task.Title, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            _list.Children.Add(row);
        }
    }
}

/// <summary>Agenda hari ini dan kalender bulan ini.</summary>
public sealed class CalendarWidget : WidgetView
{
    private readonly StackPanel _agenda = new();
    private readonly TextBlock _head = Bold(15), _title = Bold(15);
    private readonly System.Windows.Controls.Primitives.UniformGrid _month = new() { Columns = 7 };
    private string _agendaBuilt = "", _monthBuilt = "";

    public override NotchPage? Page => NotchPage.Calendar;

    protected override void Build()
    {
        var agenda = new DockPanel();
        DockPanel.SetDock(_head, Dock.Top);
        _head.Margin = new Thickness(0, 0, 0, 9);
        agenda.Children.Add(_head);
        agenda.Children.Add(_agenda);
        if (IsSmall) { Children.Add(agenda); return; }
        var month = new DockPanel();
        DockPanel.SetDock(_title, Dock.Top);
        _title.Margin = new Thickness(6, 0, 0, 4);
        month.Children.Add(_title);
        month.Children.Add(_month);
        if (IsLarge)
        {
            RowDefinitions.Add(new() { Height = new GridLength(206) });
            RowDefinitions.Add(new());
            SetRow(agenda, 1);
            agenda.Margin = new Thickness(0, 10, 0, 0);
            Children.Add(month);
            Children.Add(agenda);
        }
        else { Margin = new Thickness(18, 14, 12, 10); Columns(140, agenda, month); }
    }

    public override void Refresh()
    {
        var now = DateTime.Now;
        _head.Text = IsLarge ? T("Hari ini") : now.ToString("ddd, d MMM", Culture);
        AgendaList.Fill(App, _agenda, IsLarge ? 3 : 2, IsLarge, now, ref _agendaBuilt);
        if (IsSmall) return;
        string key = $"{now:yyyyMMdd}|{App.Settings.Current.WeekStart}|{Theme.IsLight}|{Widget.Color}";
        if (key == _monthBuilt) return;
        _monthBuilt = key;
        _title.Text = now.ToString("MMMM", Culture);
        _month.Children.Clear();
        var days = MonthGrid.Days(now, App.Settings.Current.WeekStart);
        double size = IsLarge ? 13 : 11;
        foreach (var day in days.Take(7)) _month.Children.Add(Cell(day.ToString("ddd", Culture) is { Length: > 3 } name ? name[..3] : day.ToString("ddd", Culture), "FgFaint", false, size - 1));
        foreach (var day in days.Reverse().SkipWhile((d, i) => i < 7 && d.Month != now.Month).Reverse()) _month.Children.Add(Cell($"{day.Day}", day.Month == now.Month ? "Fg" : "FgFaint", day == now.Date, size));

        Grid Cell(string text, string color, bool today, double font)
        {
            var label = new TextBlock { Text = text, FontSize = font, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            label.Tint(today ? "OnAccent" : color);
            var cell = new Grid();
            if (today)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = font + 9, Height = font + 9 };
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent");
                label.FontWeight = FontWeights.SemiBold;
                cell.Children.Add(dot);
            }
            cell.Children.Add(label);
            return cell;
        }
    }
}

/// <summary>Catatan yang bisa langsung ditulis di desktop.</summary>
public sealed class NoteWidget : WidgetView
{
    private readonly TextBox _box = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false, VerticalContentAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Padding = new Thickness(0), FontSize = 14.5, MaxLength = 20000 };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private bool _editing, _loading;

    protected override void Build()
    {
        Margin = new Thickness(14, 12, 12, 12);
        _box.Tag = T("Klik untuk menulis");
        _box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        _box.LayoutUpdated += (_, _) => FadeEnd();
        AutomationProperties.SetName(_box, T("Isi catatan"));
        _box.TextChanged += (_, _) => { if (_loading) return; _save.Stop(); _save.Start(); };
        _save.Tick += (_, _) => Save();
        Children.Add(_box);
    }

    public override bool OnTap()
    {
        _editing = true;
        _box.IsHitTestVisible = true;
        _box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Edit(_box);
        return true;
    }

    public override void OnEditEnd()
    {
        _editing = false;
        _box.IsHitTestVisible = false;
        _box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        _box.ScrollToHome();
        Save();
    }

    // Teks yang tidak muat memudar di bawah, bukan terpotong di tengah huruf.
    private void FadeEnd()
    {
        bool more = !_editing && _box.ExtentHeight > _box.ViewportHeight + 2;
        if (more == (_box.OpacityMask is not null)) return;
        _box.OpacityMask = more ? new LinearGradientBrush([new(Colors.Black, 0), new(Colors.Black, 0.74), new(Colors.Transparent, 0.97)], 90) : null;
    }

    public override void Refresh()
    {
        if (_editing || _save.IsEnabled) return;
        string text = App.Notes.Book.Find(Widget.Note)?.Text ?? "";
        if (_box.Text == text) return;
        _loading = true;
        _box.Text = text;
        _loading = false;
    }

    private void Save()
    {
        _save.Stop();
        string text = _box.Text;
        if (App.Notes.Book.Find(Widget.Note) is not null) { App.Notes.Change((b, now) => b.Update(Widget.Note, text, now)); return; }
        if (text.Trim().Length == 0) return;
        long id = App.Notes.Change((b, now) => b.Add(text, now));
        // Tanpa membangun ulang isinya, supaya kursor pengguna tidak hilang.
        Adopt(id);
        WidgetHost.Change(App, Widget.Id, w => w with { Note = id });
    }
}
