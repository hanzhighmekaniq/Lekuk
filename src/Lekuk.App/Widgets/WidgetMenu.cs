using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Widgets;

/// <summary>Panel kecil saat widget diklik kanan: ukuran, warna, isi, dan hapus.</summary>
public static class WidgetMenu
{
    public static void Open(AppServices app, WidgetWindow owner, Widget widget)
    {
        var menu = new Flyout(owner, 252);
        menu.Title(T(WidgetText.Name(widget.Kind)));
        var sizes = WidgetGrid.Sizes(widget.Kind);
        if (sizes.Length > 1)
        {
            var row = new WrapPanel { Margin = new Thickness(4, 0, 4, 6) };
            foreach (var size in sizes) row.Children.Add(Make.Chip(T(WidgetText.Name(size)), size == widget.Size, () => Change(w => w with { Size = size })));
            menu.Items.Add(row);
        }
        if (WidgetGrid.TakesColor(widget.Kind))
        {
            var row = new WrapPanel { Margin = new Thickness(4, 2, 4, 8) };
            for (int i = 0; i < AppSettings.CardColors.Length; i++)
            {
                string color = AppSettings.CardColors[i];
                var dot = new Ellipse { Width = 20, Height = 20, StrokeThickness = 2 };
                if (color.Length > 0) dot.Fill = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!;
                else dot.SetResourceReference(Shape.FillProperty, "Soft");
                if (color == widget.Color) dot.SetResourceReference(Shape.StrokeProperty, "Fg");
                var button = Make.Clickable(dot, () => Change(w => w with { Color = color }));
                button.Padding = new Thickness(4);
                AutomationProperties.SetName(button, color.Length == 0 ? T("Warna bawaan") : T("Warna {0}", i));
                row.Children.Add(button);
            }
            menu.Items.Add(row);
        }
        if ((owner.Content as WidgetCard)?.View is { CanConfigure: true } view) menu.Item("\uE70F", T("Pilih isinya"), () => view.Configure(owner));
        menu.Item("\uE713", T("Pengaturan widget"), () => app.OpenSettings("Widget"));
        menu.Item("\uE74D", T("Hapus widget"), () => WidgetHost.Remove(app, widget.Id));
        menu.OpenAtMouse();

        void Change(Func<Widget, Widget> change) { menu.Close(); WidgetHost.Change(app, widget.Id, change); }
    }
}
