using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Widgets;

/// <summary>Baterai; versi lebar menampilkan riwayat sehari terakhir.</summary>
public sealed class BatteryWidget : WidgetView
{
    private readonly RingGauge _ring = new() { Width = 100, Height = 100 };
    private readonly TextBlock _percent = Bold(24), _state = Dim("", 13), _big = Digits(46);
    private readonly PowerChart _chart = new();

    public override NotchPage? Page => NotchPage.System;

    protected override void Build()
    {
        if (IsSmall)
        {
            var gauge = new Grid();
            gauge.Children.Add(_ring);
            _percent.HorizontalAlignment = HorizontalAlignment.Center;
            gauge.Children.Add(_percent);
            _state.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(Stack(gauge, Inset(_state, 0, 8)));
            return;
        }
        _state.TextWrapping = TextWrapping.Wrap;
        Columns(128, Stack(Inset(_big, -2), _state), _chart, 12);
    }

    public override void Refresh()
    {
        var power = App.Stats.Power;
        _percent.Text = _big.Text = power.Percent is int p ? $"{p}%" : "–";
        _state.Text = power.Percent is null ? T("Tanpa baterai") : power.PluggedIn ? T("Mengisi daya") : T("Memakai baterai");
        bool low = power is { Percent: <= 20, PluggedIn: false };
        if (IsSmall) _ring.Set((power.Percent ?? 0) / 100.0, low ? Theme.Red : Paint("Accent"), Paint("Track"));
        else _chart.Set(App.Battery.History, power.Percent, Paint("Accent"), Paint("Track"), Paint("FgDim"));
    }
}

/// <summary>Garis baterai 24 jam terakhir; putus saat komputer atau Lekuk tidak berjalan.</summary>
public sealed class PowerChart : FrameworkElement
{
    private static readonly TimeSpan Span = TimeSpan.FromHours(24), Break = TimeSpan.FromMinutes(35);
    private IReadOnlyList<PowerPoint> _points = [];
    private Brush _line = Brushes.White, _track = Brushes.Gray, _text = Brushes.Gray;
    private int? _now;
    private DateTime _drawn;

    public PowerChart() => this.Drawn();

    public void Set(IReadOnlyList<PowerPoint> points, int? now, Brush line, Brush track, Brush text)
    {
        if (ReferenceEquals(points, _points) && now == _now && line == _line && DateTime.Now - _drawn < TimeSpan.FromMinutes(5)) return;
        (_points, _now, _line, _track, _text, _drawn) = (points, now, line, track, text, DateTime.Now);
        ToolTip = T("Baterai selama HanzDeck berjalan dalam 24 jam terakhir");
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double foot = 18, head = 6;
        double width = ActualWidth, plot = ActualHeight - foot - head;
        if (width < 20 || plot < 20) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, ActualHeight)); // supaya petunjuknya muncul di mana pun
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (int level in new[] { 0, 50, 100 })
            dc.DrawRectangle(_track, null, new Rect(0, head + plot * (1 - level / 100.0), width, 1));
        FormattedText Label(string text) => new(text, Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text, Segoe UI"), 11, _text, dpi);
        dc.DrawText(Label(T("24 jam lalu")), new Point(0, ActualHeight - 14));
        var end = Label(T("kini"));
        dc.DrawText(end, new Point(width - end.Width, ActualHeight - 14));

        var points = _points.Select(p => (p.At, p.Percent)).ToList();
        if (_now is int current) points.Add((DateTime.Now, current));
        var runs = new List<List<Point>>();
        DateTime? last = null;
        foreach (var (at, percent) in points)
        {
            if (last is null || at - last > Break) runs.Add([]);
            last = at;
            double x = Math.Clamp(1 - (DateTime.Now - at) / Span, 0, 1) * (width - 4);
            runs[^1].Add(new Point(x, head + plot * (1 - percent / 100.0)));
        }
        var pen = new Pen(_line, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        foreach (var run in runs.Where(r => r.Count > 1))
        {
            var geometry = new StreamGeometry();
            using (var c = geometry.Open()) { c.BeginFigure(run[0], false, false); c.PolyLineTo(run.Skip(1).ToList(), true, true); }
            dc.DrawGeometry(null, pen, geometry);
        }
        if (runs.Count > 0 && _now is not null) dc.DrawEllipse(_line, null, runs[^1][^1], 4, 4);
    }
}

/// <summary>CPU, GPU, RAM, disk, dan kecepatan internet.</summary>
public sealed class SystemWidget : WidgetView
{
    private readonly List<(TextBlock Value, LevelBar Bar, TextBlock Detail)> _rows = [];
    private readonly TextBlock _down = Bold(15), _up = Bold(15);

    public override NotchPage? Page => NotchPage.System;

    protected override void Build()
    {
        var bars = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (string name in new[] { "CPU", "GPU", "RAM", "Disk" })
        {
            var (value, detail, bar) = (Bold(13.5), Dim("", 12), new LevelBar { Height = 5 });
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            DockPanel.SetDock(value, Dock.Right);
            head.Children.Add(value);
            head.Children.Add(Dim(name, 13));
            head.Children.Add(Inset(detail, 8));
            if (IsSmall && name is ("RAM" or "Disk")) detail.Visibility = Visibility.Collapsed;
            bars.Children.Add(Inset(Stack(head, bar), 0, bars.Children.Count == 0 ? 0 : 8));
            _rows.Add((value, bar, detail));
        }
        if (IsSmall) { Children.Add(bars); return; }
        var network = Stack(Dim(T("Unduh"), 12.5), _down, Inset(Dim(T("Unggah"), 12.5), 0, 12), _up);
        Columns(200, bars, network, 24);
    }

    public override void Refresh()
    {
        var s = App.Stats;
        s.WantDetails();
        s.WantSensors();
        var gpu = s.Hardware.Main;
        Set(0, s.Cpu, SystemStats.Degrees(s.Hardware.Temperature) ?? "", HardwareState.IsHot(s.Hardware.Temperature));
        Set(1, gpu?.Load, SystemStats.Degrees(gpu?.Temperature) ?? "", HardwareState.IsHot(gpu?.Temperature));
        Set(2, s.Memory?.Percent, s.Memory is { } m ? L.Fixed(string.Create(Culture, $"{m.UsedGB:0.0}/{m.TotalGB:0} {T("GB")}")) : "");
        Set(3, s.Disk is { } d ? (int)Math.Round(d.UsedGB / d.TotalGB * 100) : null, s.Disk is { } disk ? L.Fixed($"{disk.UsedGB:0}/{disk.TotalGB:0} {T("GB")}") : "");
        _down.Text = Speed(s.Network?.Down);
        _up.Text = Speed(s.Network?.Up);

        void Set(int row, int? percent, string detail, bool hot = false)
        {
            var (value, bar, note) = _rows[row];
            string text = percent is int p ? $"{p}%" : "…";
            if (value.Text == text && note.Text == detail) return;
            (value.Text, note.Text) = (text, detail);
            bar.Set((percent ?? 0) / 100.0, percent >= 90 || hot ? Theme.Red : Paint("Accent"), 0);
        }
    }

    private static string Speed(double? bytes) => SystemStats.SpeedText(bytes);
}

/// <summary>Membuka aplikasi, folder, atau berkas.</summary>
public sealed class ShortcutsWidget : WidgetView
{
    public override bool CanConfigure => true;

    private ShortcutItem[] Items => Widget.Items.Length > 0 ? Widget.Items : App.Settings.Current.Shortcuts;

    protected override void Build()
    {
        Margin = new Thickness(10);
        int columns = IsSmall ? 2 : 4;
        var items = Items.Take(columns * 2).ToList();
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns, Rows = items.Count > columns ? 2 : 1 };
        foreach (var item in items)
        {
            FrameworkElement icon;
            if (item.Glyph is { } glyph) icon = Make.Glyph(glyph, 22);
            else
            {
                var image = new Image { Width = 30, Height = 30 };
                Make.LoadIcon(image, item.Target, 64);
                icon = image;
            }
            icon.Height = 30;
            var name = new TextBlock { Text = T(item.Name), FontSize = 11.5, Margin = new Thickness(2, 5, 2, 0), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var button = Make.Clickable(Stack(icon, name), () => Shell.Open(item.Target));
            button.Padding = new Thickness(0);
            AutomationProperties.SetName(button, T(item.Name));
            grid.Children.Add(button);
        }
        Children.Add(grid);
    }

    public override void Refresh() { }

    public override void Configure(Window owner)
    {
        if (AppPicker.Pick(App, owner) is not { } item) return;
        int most = IsSmall ? 4 : 8;
        WidgetHost.Change(App, Widget.Id, w => w with { Items = [.. w.Items.Append(item).TakeLast(most)] });
    }
}
