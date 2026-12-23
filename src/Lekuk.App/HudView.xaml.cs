using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core.Control;

namespace Lekuk.App;

/// <summary>Pesan singkat berbentuk bilah: volume, kecerahan, daya, jaringan.</summary>
public partial class HudView : UserControl
{
    private const double BarWidth = 272;

    public HudView() => InitializeComponent();

    /// <summary>Latar sendiri dipakai saat pesan melayang di atas notch yang terbuka.</summary>
    public bool Floating { set => Pill.SetResourceReference(Border.BackgroundProperty, value ? "Panel" : "Clear"); }

    /// <returns>Lebar yang dibutuhkan.</returns>
    public double Update(HudMessage m, int fps)
    {
        bool bar = m.Level is not null;
        Icon.Text = m.Icon;
        Icon.Foreground = m.Warn ? Theme.Orange : Make.Resource("Fg");
        Message.Text = m.Text;
        Message.Show(!bar);
        Bar.Show(bar);
        Bar.Set(m.Level ?? 0, Theme.Accent, fps);
        Value.Text = m.Value;
        Value.MinWidth = bar ? 38 : 0;
        AutomationProperties.SetName(this, bar ? m.Value : $"{m.Text} {m.Value}".Trim());
        if (bar) return Width = BarWidth;
        Width = double.NaN;
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Width = Math.Ceiling(DesiredSize.Width) + 4;
    }
}
