using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App.Pages;

public partial class CalendarPage : PageView
{
    private DateTime _month = DateTime.Today, _selected = DateTime.Today, _today = DateTime.Today;
    private bool _stale = true;

    public CalendarPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Direction.Turn(Before, After);
        Before.Click += (_, _) => Move(-1);
        After.Click += (_, _) => Move(1);
        Today.Click += (_, _) => Select(DateTime.Today);
        MonthTab.Checked += (_, _) => ShowWeek(false);
        WeekTab.Checked += (_, _) => ShowWeek(true);
        Entry.Submitted += () =>
        {
            if (Entry.Text.Trim().Length == 0) return;
            var task = QuickText.TaskOn(Entry.Text, _selected, DateTime.Now);
            Entry.Text = "";
            App.Tasks.Change((b, now) => b.Add(task, now));
        };
        App.Calendar.Changed += Invalidate;
        App.Tasks.Changed += Invalidate;
        App.Settings.Changed += () => { Invalidate(); RequestResize(); };
        App.ThemeChanged += Invalidate;
    }

    private bool IsWeek => App.Settings.Current.CalendarWeekView;
    private DayOfWeek First => App.Settings.Current.WeekStart;
    public override Size PageSize => new(IsWeek ? 780 : 700, 372);

    public override void Refresh()
    {
        if (_today != DateTime.Today)
        {
            if (_selected == _today) (_selected, _month) = (DateTime.Today, DateTime.Today);
            _today = DateTime.Today;
            _stale = true;
        }
        if (_stale) Build();
    }

    private void ShowWeek(bool week) { if (IsWeek != week) App.Settings.Update(s => s.CalendarWeekView = week); }

    private void Invalidate()
    {
        _stale = true;
        if (IsShown) Build();
    }

    private void Move(int step)
    {
        if (IsWeek) Select(_selected.AddDays(7 * step));
        else { _month = _month.AddMonths(step); Build(); }
    }

    private void Select(DateTime day)
    {
        (_selected, _month) = (day, day);
        Build();
    }

    private void Build()
    {
        _stale = false;
        MonthPart.Show(!IsWeek);
        WeekPart.Show(IsWeek);
        MonthTab.IsChecked = !IsWeek;
        WeekTab.IsChecked = IsWeek;
        if (IsWeek) BuildWeek(); else BuildMonth();
    }

    private Holiday[] Marks(DateTime day) => [.. HolidayCalendar.On(day, App.Settings.Current.IndonesianHolidays, App.Settings.Current.InternationalDays)];
    private static Brush HolidayRed => Theme.IsLight ? Theme.DeepRed : Theme.Red;
    private static readonly Brush International = new SolidColorBrush(Color.FromRgb(0xAD, 0x82, 0xFF));
    private static Brush Ink(HolidayKind kind) => kind switch
    {
        HolidayKind.National => HolidayRed, HolidayKind.Leave => Theme.Orange, _ => International
    };
    private static string KindName(HolidayKind kind) => kind switch
    {
        HolidayKind.National => T("Libur nasional"), HolidayKind.Leave => T("Cuti bersama"), _ => T("Internasional")
    };
    private static string Describe(Holiday mark) => KindName(mark.Kind) + "  ·  " + mark.Name;
    private static bool RedDay(DateTime day, Holiday[] marks) => day.DayOfWeek == DayOfWeek.Sunday || marks.Any(m => m.Kind == HolidayKind.National);

    private void BuildMonth()
    {
        var days = MonthGrid.Days(_month, First);
        App.Calendar.Ensure(days[0], days[^1].AddDays(1));
        var tasks = App.Tasks.Book.Between(days[0], days[^1].AddDays(1));
        Heading.Text = Capital(Date(_month, "MMMM yyyy"));

        Weekdays.Children.Clear();
        foreach (var day in days.Take(7))
        {
            var name = Make.Text(Capital(ShortDay(day)), "Dim", 12);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            if (day.DayOfWeek == DayOfWeek.Sunday) name.Foreground = HolidayRed;
            Weekdays.Children.Add(name);
        }
        Days.Children.Clear();
        foreach (var day in days) Days.Children.Add(Cell(day, tasks));

        DayName.Text = Capital(Date(_selected, "dddd, d MMMM"));
        Legend.Children.Clear();
        foreach (var kind in Enum.GetValues<HolidayKind>())
        {
            if (kind == HolidayKind.International ? !App.Settings.Current.InternationalDays : !App.Settings.Current.IndonesianHolidays) continue;
            var label = Make.Text(KindName(kind), "Dim", 11.5);
            label.Margin = new Thickness(0, 0, 9, 0);
            Legend.Children.Add(Dot(Ink(kind), 6, 4));
            Legend.Children.Add(label);
        }
        Agenda.Children.Clear();
        foreach (var mark in Marks(_selected))
        {
            var details = new StackPanel { Margin = new Thickness(10, 5, 5, 5) };
            var title = Make.Text(mark.Name, "Strong", 13.5);
            title.TextWrapping = TextWrapping.Wrap;
            details.Children.Add(title);
            details.Children.Add(Make.Text(KindName(mark.Kind), "Dim", 12));
            var band = new Border { Child = details, BorderBrush = Ink(mark.Kind), BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(3, 9, 9, 3), Margin = new Thickness(8, 0, 6, 6) };
            band.SetResourceReference(Border.BackgroundProperty, "Soft");
            Agenda.Children.Add(band);
        }
        foreach (var item in App.Calendar.On(_selected)) Agenda.Children.Add(Row(item));
        foreach (var task in App.Tasks.Book.Between(_selected, _selected.AddDays(1))) Agenda.Children.Add(Row(task));
        Empty.Show(Agenda.Children.Count == 0);
    }

    private FrameworkElement Cell(DateTime day, IReadOnlyList<TaskItem> tasks)
    {
        var marks = Marks(day);
        bool today = day == DateTime.Today, red = RedDay(day, marks);
        var number = new TextBlock { Text = day.Day.ToString(), FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (today) { number.FontWeight = FontWeights.SemiBold; number.Tint("OnAccent"); }
        else if (red) { number.Foreground = HolidayRed; number.FontWeight = FontWeights.SemiBold; }
        else if (day.Month != _month.Month) number.Tint("FgFaint");
        var circle = new Border { Child = number, Width = 26, Height = 26, CornerRadius = new CornerRadius(13) };
        if (today && red) { circle.Background = Theme.DeepRed; number.Foreground = Brushes.White; }
        else if (today) circle.SetResourceReference(Border.BackgroundProperty, "Accent");

        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 5, Margin = new Thickness(0, 2, 0, 0) };
        foreach (var mark in marks)
            dots.Children.Add(new Border { Width = 10, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(1, 0, 1, 0), Background = Ink(mark.Kind) });
        var items = App.Calendar.On(day).ToList();
        foreach (var color in items.Select(i => Source(i.SourceId)).OfType<CalendarSource>().Distinct().Take(3).Select(CalendarService.Color)) dots.Children.Add(Dot(color, 5));
        int due = tasks.Count(t => t.When?.Date == day && t.Done is null);
        if (due > 0) dots.Children.Add(Dot(Make.Resource("FgDim"), 5));

        var content = new StackPanel { Opacity = day.Month == _month.Month ? 1 : 0.55 };
        content.Children.Add(circle);
        content.Children.Add(dots);
        var cell = Make.Clickable(content, () => { if (day.Month == _month.Month) { _selected = day; Build(); } else Select(day); });
        cell.Padding = new Thickness(0);
        if (day == _selected) cell.SetResourceReference(BackgroundProperty, "Soft");
        string info = string.Join("\n", marks.Select(Describe));
        if (info.Length > 0) cell.ToolTip = info;
        AutomationProperties.SetName(cell, Date(day, "d MMMM yyyy") + (info.Length > 0 ? ", " + info : "") + (items.Count + due > 0 ? ", " + T("{0} agenda", items.Count + due) : ""));
        return cell;
    }

    private void BuildWeek()
    {
        var start = MonthGrid.WeekStart(_selected, First);
        App.Calendar.Ensure(start, start.AddDays(7));
        var end = start.AddDays(6);
        Heading.Text = start.Month == end.Month && DayFirst ? $"{start.Day} - {Date(end, "d MMMM yyyy")}" : $"{Date(start, "d MMM")} - {Date(end, "d MMM yyyy")}";
        WeekPart.Children.Clear();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            const int max = 5;
            var column = new StackPanel { Margin = new Thickness(4, 6, 4, 0) };
            var name = Make.Text($"{Capital(ShortDay(day))} {day.Day}", day == DateTime.Today ? null : "Dim", 13);
            if (day == DateTime.Today) { name.FontWeight = FontWeights.SemiBold; name.Tint("Accent"); if (Theme.IsLight) name.Tint("Fg"); }
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var marks = Marks(day);
            if (RedDay(day, marks)) name.Foreground = HolidayRed;
            name.Margin = new Thickness(0, 0, 0, 6);
            column.Children.Add(name);
            var entries = marks.Select(m => (Title: m.Name, Time: KindName(m.Kind), Color: Ink(m.Kind)))
                .Concat(App.Calendar.On(day).Select(i => (i.Title, Time: i.AllDay ? "" : TaskText.Clock(i.Start), Color: Source(i.SourceId) is { } s ? CalendarService.Color(s) : Theme.Gray)))
                .Concat(App.Tasks.Book.Between(day, day.AddDays(1)).Where(t => t.Done is null && t.When?.Date == day).Select(t => (t.Title, Time: t.AllDay ? "" : TaskText.Clock(t.When!.Value), Color: Make.Resource("FgDim")))).ToList();
            foreach (var e in entries.Take(entries.Count > max ? max - 1 : max))
            {
                var text = new StackPanel();
                if (e.Time.Length > 0) text.Children.Add(Make.Text(e.Time, "Dim", 11.5));
                text.Children.Add(new TextBlock { Text = e.Title, FontSize = 12.5, LineHeight = 16, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 33, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis });
                var dot = Dot(e.Color, 6, 6);
                (dot.VerticalAlignment, dot.Margin) = (VerticalAlignment.Top, new Thickness(1, 6, 6, 0));
                var row = new DockPanel { Margin = new Thickness(0, 5, 0, 0), Background = Brushes.Transparent, ToolTip = e.Time.Length > 0 ? $"{e.Time}  {e.Title}" : e.Title };
                row.Children.Add(dot);
                row.Children.Add(text);
                column.Children.Add(row);
            }
            if (entries.Count > max) { var more = Make.Text(T("+{0} lagi", entries.Count - max + 1), "Dim", 12); more.Margin = new Thickness(11, 4, 0, 0); column.Children.Add(more); }
            var target = day;
            var card = Make.Clickable(column, () => { ShowWeek(false); Select(target); });
            (card.Padding, card.Margin, card.HorizontalContentAlignment) = (new Thickness(0), new Thickness(2, 0, 2, 0), HorizontalAlignment.Stretch);
            card.SetResourceReference(TemplateProperty, "TopButton");
            card.SetResourceReference(BackgroundProperty, day == DateTime.Today ? "Soft" : "Faint");
            AutomationProperties.SetName(card, Date(day, "dddd, d MMMM") + ", " + T("{0} agenda", entries.Count));
            WeekPart.Children.Add(card);
        }
    }

    private CalendarSource? Source(string id) => App.Settings.Current.Calendars.FirstOrDefault(c => c.Id == id);

    private FrameworkElement Row(AgendaItem item)
    {
        var source = Source(item.SourceId);
        string time = item.AllDay ? T("Seharian") : item.End.Date == item.Start.Date ? $"{TaskText.Clock(item.Start)} - {TaskText.Clock(item.End)}" : T("Mulai {0}", TaskText.Schedule(new QuickTask("", null, item.Start), DateTime.Now));
        var text = new StackPanel { Margin = new Thickness(0, 5, 0, 5), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = item.Title, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis }.Own());
        text.Children.Add(Make.Text(item.Location.Length > 0 ? $"{time}, {item.Location}" : time, "Dim", 12));
        var main = new DockPanel();
        main.Children.Add(Dot(source is null ? Theme.Gray : CalendarService.Color(source), 8, 10));
        main.Children.Add(text);
        string link = AppSettings.IsWebUrl(item.Link) ? item.Link : AppSettings.IsWebUrl(item.Location) ? item.Location : "";
        var row = Make.Row(main, link.Length > 0 ? () => Shell.Open(link) : null);
        row.ToolTip = source is null ? item.Title : $"{item.Title}\n{source.Name}";
        return row;
    }

    private FrameworkElement Row(TaskItem task)
    {
        bool done = task.Done is not null;
        var check = new CheckBox { IsChecked = done, Margin = new Thickness(-6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        check.SetResourceReference(StyleProperty, "RoundCheck");
        AutomationProperties.SetName(check, done ? T("Tandai belum selesai: {0}", task.Title) : T("Selesaikan: {0}", task.Title));
        check.WhenToggled(_ => App.Tasks.Change((b, now) => b.SetDone(task.Id, !done, now)));
        var title = new TextBlock { Text = task.Title, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.Own();
        if (done) { title.TextDecorations = TextDecorations.Strikethrough; title.Tint("FgFaint"); }
        var main = new DockPanel();
        main.Children.Add(check);
        main.Children.Add(title);
        if (task.Repeat is { } repeat && !done)
        {
            var mark = Make.Glyph("\uE8EE", 12);
            (mark.ToolTip, mark.Margin) = (repeat.Text, new Thickness(8, 0, 0, 0));
            mark.Tint("FgDim");
            main.Children.Insert(1, mark);
            DockPanel.SetDock(mark, System.Windows.Controls.Dock.Right);
        }
        return Make.Row(main, null, task.AllDay ? [] : [Make.Text(TaskText.Clock(task.When!.Value))]);
    }

    private static Ellipse Dot(Brush color, double size, double right = 0) =>
        new() { Width = size, Height = size, Fill = color, Margin = new Thickness(right > 0 ? 0 : 1.5, 0, right > 0 ? right : 1.5, 0), VerticalAlignment = VerticalAlignment.Center };
}
