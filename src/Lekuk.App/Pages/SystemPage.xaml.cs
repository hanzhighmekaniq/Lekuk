using Lekuk.App.Ui;

namespace Lekuk.App.Pages;

public partial class SystemPage : PageView
{
    public SystemPage(AppServices app) : base(app) => InitializeComponent();

    public override void Refresh()
    {
        var s = App.Stats;
        CpuRing.Set((s.Cpu ?? 0) / 100.0, Theme.Accent, Theme.Track);
        CpuValue.Text = s.Cpu is int cpu ? $"{cpu}%" : "…";
        RamRing.Set((s.Memory?.Percent ?? 0) / 100.0, Theme.Accent, Theme.Track);
        RamValue.Text = s.Memory is { } m ? $"{m.Percent}%" : "…";
        RamDetail.Text = s.Memory is { } d ? Fixed(string.Create(Culture, $"RAM {d.UsedGB:0.0}/{d.TotalGB:0} {T("GB")}")) : "RAM";

        var power = s.Power;
        BatteryRing.Set((power.Percent ?? 0) / 100.0, power is { Percent: <= 20, PluggedIn: false } ? Theme.Red : Theme.Accent, Theme.Track);
        BatteryValue.Text = power.Percent is int b ? $"{b}%" : "–";
        BatteryDetail.Text = power.Percent is null ? T("Tanpa baterai") : power.PluggedIn ? T("Terhubung listrik") : T("Memakai baterai");
    }
}
