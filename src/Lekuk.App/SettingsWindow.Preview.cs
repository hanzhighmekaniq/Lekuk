using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

public partial class SettingsWindow
{
    // Gunakan bentuk dan isi bilah yang sebenarnya, termasuk jam, cincin, warna, dan butiran.
    private void NotchPreview()
    {
        if (_into is not null) return;
        var shape = new NotchShape();
        var back = new NotchBack(_app, shape);
        var bar = new IdleBar { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        bar.SetResourceReference(ForegroundProperty, "Fg");
        bar.SetResourceReference(FontFamilyProperty, "TextFont");
        var content = new Grid { Children = { shape, bar } }.Drawn();
        var view = new Viewbox
        {
            Child = content, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
            StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(14, 0, 14, 0),
        };
        var scene = new Border
        {
            Height = 106, Child = view, CornerRadius = new(15), Margin = new(0, 0, 0, 16),
            Background = (Brush)FindResource("PreviewSky"), IsHitTestVisible = false,
        };
        AutomationProperties.SetName(scene, T("Pratinjau"));
        RowsPanel.Children.Add(scene);
        scene.Loaded += (_, _) =>
        {
            _settings.Changed += Refresh;
            _app.ThemeChanged += Refresh;
            _app.Tick += Tick;
            Refresh();
        };
        scene.Unloaded += (_, _) =>
        {
            _settings.Changed -= Refresh;
            _app.ThemeChanged -= Refresh;
            _app.Tick -= Tick;
        };

        void Tick()
        {
            var s = _settings.Current;
            var width = bar.Update(_app, s.NotchMinimal ? ClosedLook.Minimal : ClosedLook.Full);
            if (bar.Width == width) return;
            shape.ClosedWidth = bar.Width = width;
            content.Width = width + 18;
        }

        void Refresh()
        {
            var s = _settings.Current;
            var monitor = _app.NotchMonitor;
            double scale = NotchRules.Scale(s.ScalePercent, monitor.Width / DisplayInfo.ScaleOf(monitor)) / 100.0;
            bool floating = s.Style == NotchStyle.Floating;
            back.Apply(monitor, scale);
            shape.ClosedHeight = bar.Height = content.Height = NotchRules.ClosedHeight(s, monitor.Device == DisplayInfo.Primary().Device, scale);
            content.LayoutTransform = new ScaleTransform(scale, scale);
            view.Margin = new(14, floating ? s.TopMargin * scale : 0, 14, 0);
            Tick();
        }
    }
}
