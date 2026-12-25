using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App.Pages;

/// <summary>Beban dan suhu prosesor, kartu grafis, memori, dan baterai.</summary>
public partial class SystemPage : PageView
{
    private const int MostGpus = 2;

    /// <summary>Satu cincin dengan angka di tengah, nama, dan rinciannya.</summary>
    private sealed class Dial : StackPanel
    {
        private readonly RingGauge _ring = new();
        private readonly TextBlock _value = new() { FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _name = new() { HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 9, 0, 0) };
        private readonly TextBlock _detail = new() { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };

        public Dial()
        {
            VerticalAlignment = VerticalAlignment.Center;
            _value.SetResourceReference(StyleProperty, "Title");
            _value.FontSize = 18;
            _name.SetResourceReference(StyleProperty, "Strong");
            _name.FontSize = 13;
            _detail.SetResourceReference(StyleProperty, "Dim");
            _detail.FontSize = 12;
            Children.Add(new Grid { Width = 74, Height = 74, Children = { _ring, _value } });
            Children.Add(_name);
            Children.Add(_detail);
        }

        public void Set(int? percent, string name, string detail, bool alarm = false)
        {
            _ring.Set((percent ?? 0) / 100.0, alarm ? Theme.Red : Theme.Accent, Theme.Track);
            _value.Text = percent is int p ? $"{p}%" : "–";
            (_name.Text, _detail.Text) = (name, detail);
            if (alarm) _detail.Foreground = Theme.Red; else _detail.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
        }
    }

    private readonly Dial _cpu = new(), _ram = new(), _battery = new();
    private readonly Dial[] _gpus = [.. Enumerable.Range(0, MostGpus).Select(_ => new Dial())];

    public SystemPage(AppServices app) : base(app)
    {
        InitializeComponent();
        foreach (var dial in (Dial[])[_cpu, .. _gpus, _ram, _battery]) Dials.Children.Add(dial);
    }

    public override Size PageSize => new(560, App.Stats.Hardware.FanRpm is null ? 214 : 236);

    protected override void OnShown() => App.Stats.WantSensors();

    public override void Refresh()
    {
        var s = App.Stats;
        if (IsShown) s.WantSensors();
        var hardware = s.Hardware;
        _cpu.Set(s.Cpu, "CPU", Join(SystemStats.Degrees(hardware.Temperature), hardware.CpuGHz is { } speed ? string.Create(Culture, $"{speed:0.0} GHz") : null), HardwareState.IsHot(hardware.Temperature));
        for (int i = 0; i < MostGpus; i++)
        {
            var gpu = hardware.Gpus.ElementAtOrDefault(i);
            _gpus[i].Show(gpu is not null);
            if (gpu is null) continue;
            _gpus[i].Set(gpu.Load, gpu.ShortName, Join(SystemStats.Degrees(gpu.Temperature), gpu.MemoryGB is { } used ? string.Create(Culture, $"{used:0.0} {T("GB")}") : null), HardwareState.IsHot(gpu.Temperature));
            _gpus[i].ToolTip = gpu.Name;
        }
        _ram.Set(s.Memory?.Percent, "RAM", s.Memory is { } d ? Fixed(string.Create(Culture, $"{d.UsedGB:0.0}/{d.TotalGB:0} {T("GB")}")) : "");

        var power = s.Power;
        _battery.Show(power.Percent is not null);
        _battery.Set(power.Percent, T("Baterai"), power.PluggedIn ? T("Mengisi daya") : T("Memakai baterai"), power is { Percent: <= 20, PluggedIn: false });

        string fan = hardware.Fans.Length > 0 ? Fixed($"{T("Kipas")}  {string.Join("  ·  ", hardware.Fans.Select(rpm => string.Create(Culture, $"{rpm:N0} RPM")))}") : "";
        if (fan.Length > 0 != Fan.Text.Length > 0) RequestResize();
        Fan.Text = fan;
        Fan.Show(fan.Length > 0);
    }

    private static string Join(params string?[] parts) => Fixed(string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p))));
}
