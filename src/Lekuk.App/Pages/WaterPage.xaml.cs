using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App.Pages;

public partial class WaterPage : PageView
{
    private bool _stale = true;

    public WaterPage(AppServices app) : base(app)
    {
        InitializeComponent();
        App.Water.Changed += () => { _stale = true; if (IsShown) Refresh(); };
        App.ThemeChanged += () => _stale = true;
    }

    public override Size PageSize => new(600, 262);

    public override void Refresh()
    {
        if (_stale) Build();
        var now = DateTime.Now;
        NextText.Text = App.Water.Next(now) is { } next ? T("Pengingat berikutnya {0}", next.Date == now.Date ? TaskText.Clock(next) : T("besok {0}", TaskText.Clock(next)))
            : T("Pengingat mati. Nyalakan di Pengaturan.");
    }

    private void Build()
    {
        _stale = false;
        var s = App.Settings.Current;
        int total = App.Water.Total;
        bool ring = s.WaterStyle == WaterStyle.Ring;
        RingPart.Show(ring);
        GlassPart.Show(!ring);
        Ring.Set(App.Water.Progress, Theme.Accent, Theme.Track);
        Total.Text = ClassicTotal.Text = WaterBook.Volume(total);
        Goal.Text = ClassicGoal.Text = T("dari {0}", WaterBook.Volume(s.WaterGoal));
        Remaining.Text = total >= s.WaterGoal ? T("Target hari ini tercapai") : T("Kurang {0} lagi", WaterBook.Volume(s.WaterGoal - total));

        Amounts.Children.Clear();
        Amounts.Children.Add(Make.Button($"+ {WaterBook.Volume(s.WaterGlass)}", () => App.Water.Add(s.WaterGlass), true));
        foreach (int ml in new[] { 100, 350, 500 }.Where(v => v != s.WaterGlass))
        {
            var button = Make.Button(WaterBook.Volume(ml), () => App.Water.Add(ml));
            button.Margin = new Thickness(6, 0, 0, 0);
            button.Padding = new Thickness(10, 7, 10, 7);
            Amounts.Children.Add(button);
        }
        var undo = Make.IconButton("\uE7A7", T("Batalkan catatan terakhir"), App.Water.Undo);
        undo.Margin = new Thickness(4, 0, 0, 0);
        undo.IsEnabled = total > 0;
        Amounts.Children.Add(undo);

        Glasses.Children.Clear();
        int count = Math.Min(12, (int)Math.Ceiling(s.WaterGoal / (double)s.WaterGlass)), full = Math.Min(count, total / s.WaterGlass);
        if (!ring) for (int i = 0; i < count; i++) Glasses.Children.Add(Glass(i < full, s.WaterGlass));

        var days = App.Water.Week;
        Chart.Child = Charts.Columns([.. days.Select((d, i) => new Column(i == days.Count - 1 ? T("Hari ini") : d.Day.ToString("ddd", Culture), d.Ml,
            $"{d.Day.ToString("dddd, d MMM", Culture)}: {WaterBook.Volume(d.Ml)}"))], s.WaterGoal, WaterBook.Volume(s.WaterGoal), 74);
    }

    private Button Glass(bool full, int ml)
    {
        var shape = new Path { Data = Geometry.Parse("M1,1 L21,1 L18.6,25 Q18.4,27 16.4,27 L5.6,27 Q3.6,27 3.4,25 Z"), StrokeThickness = 1.6 };
        shape.SetResourceReference(Shape.StrokeProperty, full ? "Accent" : "FgFaint");
        if (full) shape.SetResourceReference(Shape.FillProperty, "Accent");
        var button = Make.Clickable(shape, () => { if (full) App.Water.Undo(); else App.Water.Add(ml); });
        button.Padding = new Thickness(3);
        button.Margin = new Thickness(0, 0, 1, 2);
        AutomationProperties.SetName(button, full ? T("Batalkan catatan terakhir") : T("Tambah {0}", WaterBook.Volume(ml)));
        return button;
    }
}
