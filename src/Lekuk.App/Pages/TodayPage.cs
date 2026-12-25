using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.App.Widgets;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Pages;

/// <summary>Hari ini sekilas: dua widget pilihan, acara dan tugas pekan ini, dan notifikasi terbaru.</summary>
public sealed class TodayPage : PageView
{
    private const double Card = 168;

    private readonly TextBlock _date = Make.Text("", "Strong", 16);
    private readonly StackPanel _cards = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 0, 12, 0) };
    private readonly List<WidgetView> _views = [];
    private WidgetKind[] _shown = [];
    private string _built = "";

    public TodayPage(AppServices app) : base(app)
    {
        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(18, 0, -12, 0) };
        var all = new DockPanel { Margin = new Thickness(24, 6, 24, 16) };
        _date.Margin = new Thickness(4, 0, 0, 10);
        var left = new StackPanel { Children = { _date, _cards } };
        DockPanel.SetDock(left, Dock.Left);
        all.Children.Add(left);
        all.Children.Add(scroll);
        Content = all;
        App.Settings.Changed += RefreshIfShown;
        App.Calendar.Changed += RefreshIfShown;
        App.Tasks.Changed += RefreshIfShown;
        App.Notices.Changed += RefreshIfShown;
        App.Alerts.TodayChanged += RefreshIfShown;
    }

    public override Size PageSize => new(760, 50 + 6 + 32 + Card + 16);

    private void RefreshIfShown() { if (IsShown) Refresh(); }

    public override void Refresh()
    {
        ShowCards(App.Settings.Current.TodayWidgets);
        foreach (var view in _views) view.Refresh();
        ShowList(DateTime.Now);
    }

    private void ShowCards(WidgetKind[] kinds)
    {
        if (_shown.SequenceEqual(kinds)) return;
        _shown = kinds;
        _cards.Children.Clear();
        _views.Clear();
        for (int i = 0; i < kinds.Length; i++)
        {
            var kind = kinds[i];
            var view = WidgetView.Create(App, new($"notch-{i}", kind, WidgetSize.Small, 0, 0));
            _views.Add(view);
            var face = new Border { Child = view, CornerRadius = new CornerRadius(18) };
            face.SetResourceReference(Border.BackgroundProperty, "Soft");
            var card = new Border { Child = face, Width = Card, Height = Card, Margin = new Thickness(i == 0 ? 0 : 10, 0, 0, 0), Background = Brushes.Transparent };
            AutomationProperties.SetName(card, T(WidgetText.Name(kind)));
            var grip = new ScaleTransform();
            (card.RenderTransform, card.RenderTransformOrigin) = (grip, new Point(0.5, 0.5));
            card.MouseLeftButtonDown += (_, _) => Motion.Press(grip, 0.97, 0.97);
            card.MouseLeave += (_, _) => { if (grip.ScaleX != 1) Motion.Release(grip); };
            card.MouseLeftButtonUp += (_, e) =>
            {
                Motion.Release(grip);
                e.Handled = true;
                if (!view.OnTap() && view.Page is { } page) App.OpenPage(page);
            };
            _cards.Children.Add(card);
        }
    }

    private void ShowList(DateTime now)
    {
        _date.Text = Capital(L.Date(now, "dddd, d MMMM"));
        App.Calendar.Ensure(now.Date, now.Date.AddDays(7));
        var plans = new List<(DateTime Day, DateTime Order, string Title, string Time, Brush? Color)>();
        var sources = App.Settings.Current.Calendars.ToDictionary(c => c.Id);
        for (int i = 0; i < 7; i++)
        {
            var day = now.Date.AddDays(i);
            foreach (var item in App.Calendar.On(day).Where(x => x.AllDay || x.End > now))
                plans.Add((day, item.AllDay ? day : item.Start, item.Title, item.AllDay ? T("Seharian") : TaskText.Clock(item.Start), sources.TryGetValue(item.SourceId, out var source) ? CalendarService.Color(source) : null));
            foreach (var task in App.Tasks.Book.Between(day, day.AddDays(1)).Where(t => t.Done is null && t.When is not null))
                plans.Add((day, task.AllDay ? day : task.When!.Value, task.Title, task.AllDay ? T("Seharian") : TaskText.Clock(task.When!.Value), null));
        }
        bool preview = App.Settings.Current.NotificationPreview;
        var news = App.Notices.Today.Select(n => (At: n.At.LocalDateTime, Title: preview ? n.Title : n.App, Detail: preview ? n.Body.ReplaceLineEndings(" ") : T("Notifikasi baru"), Open: (Action)(() => App.Notices.Open(n))))
            .Concat(App.Alerts.Today.Select(x => (x.At, x.Alert.Title, Detail: x.Alert.Body, Open: (Action)(() => App.OpenPage(NotchPage.Notifications))))).OrderByDescending(x => x.At).Take(4).ToList();
        // Keduanya terlihat tanpa digulir selama isinya tidak banyak.
        plans = [.. plans.OrderBy(p => p.Order).Take(news.Count switch { 0 => 5, 1 => 4, _ => 3 })];

        string key = $"{now:yyyyMMdd}|{Theme.IsLight}|{string.Join('|', plans.Select(p => $"{p.Day:dd}{p.Time}{p.Title}"))}|{string.Join('|', news.Select(n => $"{n.At:HHmm}{n.Title}{n.Detail}"))}";
        if (key == _built) return;
        _built = key;
        _list.Children.Clear();
        Heading("Pekan ini", NotchPage.Calendar);
        if (plans.Count == 0) Quiet("Belum ada acara atau tugas pekan ini.");
        foreach (var (day, _, title, time, color) in plans)
        {
            var mark = new Border { Width = 4, Height = 17, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 10, 0) };
            if (color is not null) mark.Background = color; else mark.SetResourceReference(Border.BackgroundProperty, "Accent");
            string when = day == now.Date ? T("Hari ini") : day == now.Date.AddDays(1) ? T("Besok") : Capital(day.ToString("ddd d", Culture));
            _list.Children.Add(Line(mark, title, $"{when}, {time}", () => App.OpenPage(color is null ? NotchPage.Tasks : NotchPage.Calendar)));
        }
        Heading("Notifikasi terbaru", NotchPage.Notifications);
        if (news.Count == 0) Quiet("Belum ada notifikasi hari ini.");
        foreach (var (at, title, detail, open) in news) _list.Children.Add(Line(null, detail.Length > 0 ? $"{title}: {detail}" : title, TaskText.Clock(at), open));
    }

    private void Heading(string text, NotchPage page)
    {
        var name = Make.Text(T(text), "Dim", 12.5);
        name.FontWeight = FontWeights.SemiBold;
        var button = Make.Clickable(name, () => App.OpenPage(page), "RowButton");
        (button.Height, button.Margin) = (24, new Thickness(0, _list.Children.Count == 0 ? 0 : 8, 0, 0));
        AutomationProperties.SetName(button, T(text));
        _list.Children.Add(button);
    }

    private void Quiet(string text)
    {
        var line = Make.Text(T(text), "Dim", 13);
        line.Margin = new Thickness(10, 3, 0, 5);
        line.Tint("FgFaint");
        _list.Children.Add(line);
    }

    private static Button Line(FrameworkElement? mark, string title, string side, Action open)
    {
        var at = Make.Text(side, "Dim", 12);
        at.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(at, Dock.Right);
        var row = new DockPanel();
        row.Children.Add(at);
        if (mark is not null) row.Children.Add(mark);
        row.Children.Add(new TextBlock { Text = title, FontSize = 13.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.Own());
        var button = Make.Clickable(row, open, "RowButton");
        button.Height = 29;
        AutomationProperties.SetName(button, $"{title}, {side}");
        return button;
    }
}
