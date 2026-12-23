using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Lekuk.App.Ui;

public sealed record Column(string Label, double Value, string Tip);

/// <summary>Grafik kecil satu deret: batang tipis, satu warna, angka hanya pada yang ditekankan.</summary>
public static class Charts
{
    private const double BarWidth = 14;

    /// <summary>Kolom per hari dengan garis target; kolom terakhir adalah yang ditekankan.</summary>
    public static FrameworkElement Columns(IReadOnlyList<Column> items, double goal, string goalLabel, double plotHeight)
    {
        const double head = 16;
        double max = Math.Max(goal, items.Max(i => i.Value)) * 1.02, scale = (plotHeight - head) / max;
        var grid = new Grid();
        grid.RowDefinitions.Add(new() { Height = new GridLength(plotHeight) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        foreach (var _ in items) grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        Place(new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Fill = Make.Resource("Track") }, 0, 0, items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            bool strong = i == items.Count - 1;
            var hit = new Grid { Background = Brushes.Transparent, ToolTip = item.Tip };
            ToolTipService.SetInitialShowDelay(hit, 120);
            double height = item.Value > 0 ? Math.Max(3, item.Value * scale) : 0;
            var bar = new Border { Width = BarWidth, Height = height, CornerRadius = new CornerRadius(Math.Min(4, height), Math.Min(4, height), 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
            bar.SetResourceReference(Border.BackgroundProperty, strong ? "Accent" : "FgFaint");
            if (!strong) bar.Opacity = 0.6;
            hit.Children.Add(bar);
            Place(hit, 0, i);
            var label = Make.Text(item.Label, "Dim", 11.5);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 5, 0, 0);
            if (strong) label.Tint("Fg");
            Place(label, 1, i);
        }

        double y = goal * scale;
        var line = new Line { X2 = 1, Stretch = Stretch.Fill, StrokeThickness = 1.5, StrokeDashArray = [4, 3], VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, y), IsHitTestVisible = false };
        line.SetResourceReference(Shape.StrokeProperty, "FgDim");
        Place(line, 0, 0, items.Count);
        var name = Make.Text(goalLabel, "Dim", 11.5);
        name.VerticalAlignment = VerticalAlignment.Bottom;
        name.Margin = new Thickness(6, 0, 0, Math.Max(0, y - 8));
        Place(name, 0, items.Count);
        return grid;

        void Place(UIElement element, int row, int column, int span = 1)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            Grid.SetColumnSpan(element, span);
            grid.Children.Add(element);
        }
    }

    /// <summary>Batang mendatar dengan nama di atasnya dan nilai di ujungnya.</summary>
    public static FrameworkElement Bars(IReadOnlyList<Column> items, IReadOnlyList<string> values, double width)
    {
        double max = items.Max(i => i.Value);
        var stack = new StackPanel();
        for (int i = 0; i < items.Count; i++)
        {
            var label = Make.Text(items[i].Label, "Dim", 12.5);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0) };
            var bar = new Border { Height = 10, Width = Math.Max(3, items[i].Value / max * (width - 64)), CornerRadius = new CornerRadius(0, 4, 4, 0) };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            var value = Make.Text(values[i], null, 12.5);
            value.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(bar);
            row.Children.Add(value);
            var part = new StackPanel { Background = Brushes.Transparent, ToolTip = items[i].Tip, Margin = new Thickness(0, i == 0 ? 0 : 9, 0, 0) };
            part.Children.Add(label);
            part.Children.Add(row);
            stack.Children.Add(part);
        }
        return stack;
    }
}
