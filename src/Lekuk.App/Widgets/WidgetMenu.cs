using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Widgets;
using Lekuk.Windows;

namespace Lekuk.App.Widgets;

/// <summary>Panel kecil saat widget diklik kanan: ukuran, warna, isi, dan hapus.</summary>
public static class WidgetMenu
{
    public static void Open(AppServices app, WidgetWindow owner, Widget widget)
    {
        nint hwnd = new WindowInteropHelper(owner).Handle;
        var panel = new StackPanel { Width = 236 };
        var card = new Border { Child = panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 8) };
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Track");
        card.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var popup = new Popup { Child = card, PlacementTarget = owner, Placement = PlacementMode.MousePoint, AllowsTransparency = true, StaysOpen = false };

        var title = Make.Text(T(WidgetText.Name(widget.Kind)), "Strong");
        title.Margin = new Thickness(4, 0, 0, 8);
        panel.Children.Add(title);
        var sizes = WidgetGrid.Sizes(widget.Kind);
        if (sizes.Length > 1)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            foreach (var size in sizes) row.Children.Add(Make.Chip(T(WidgetText.Name(size)), size == widget.Size, () => Change(w => w with { Size = size })));
            panel.Children.Add(row);
        }
        if (WidgetGrid.TakesColor(widget.Kind))
        {
            var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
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
            panel.Children.Add(row);
        }
        if (Child(owner) is { CanConfigure: true } view) Item("\uE70F", T("Pilih isinya"), () => view.Configure(owner));
        Item("\uE713", T("Pengaturan widget"), () => app.OpenSettings("Widget"));
        Item("\uE74D", T("Hapus widget"), () => WidgetHost.Remove(app, widget.Id));

        // Popup hanya bisa tertutup sendiri bila jendelanya aktif.
        nint before = OverlayWindow.Foreground();
        OverlayWindow.SetActivatable(hwnd, true);
        owner.Activate();
        owner.Deactivated += OnLeave;
        popup.Closed += (_, _) =>
        {
            owner.Deactivated -= OnLeave;
            OverlayWindow.SetActivatable(hwnd, false);
            if (owner.IsActive) OverlayWindow.Activate(before);
        };
        popup.IsOpen = true;

        void OnLeave(object? sender, EventArgs e) => popup.IsOpen = false;
        void Change(Func<Widget, Widget> change) { popup.IsOpen = false; WidgetHost.Change(app, widget.Id, change); }
        void Item(string icon, string label, Action run)
        {
            var glyph = Make.Glyph(icon, 14);
            glyph.Width = 26;
            var line = new StackPanel { Orientation = Orientation.Horizontal, Height = 34 };
            line.Children.Add(glyph);
            line.Children.Add(new TextBlock { Text = label, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            var button = Make.Clickable(line, () => { popup.IsOpen = false; run(); }, "RowButton");
            button.Padding = new Thickness(2, 0, 2, 0);
            AutomationProperties.SetName(button, label);
            panel.Children.Add(button);
        }
        static WidgetView? Child(Window window) => (window.Content as WidgetCard)?.View;
    }
}
