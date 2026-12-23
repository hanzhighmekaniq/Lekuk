using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.Core;

namespace Lekuk.App;

public partial class SettingsWindow : Window
{
    private static readonly (string, IdleSlot)[] Slots =
    [
        ("Kosong", IdleSlot.Empty), ("Jam", IdleSlot.Clock), ("Tanggal", IdleSlot.Date),
        ("Baterai", IdleSlot.Battery), ("CPU", IdleSlot.Cpu), ("RAM", IdleSlot.Ram),
    ];

    private readonly SettingsService _settings;
    private readonly AiMonitor _ai;

    public SettingsWindow(SettingsService settings, AiMonitor ai)
    {
        _ai = ai;
        _settings = settings;
        ThemeMode = ThemeMode.System;
        InitializeComponent();
        Build();
        ShowStatus();
        _settings.Saved += ShowStatus;
        _ai.ConnectionChanged += Build;
        Closed += (_, _) => { _ai.ConnectionChanged -= Build; _settings.Saved -= ShowStatus; _settings.Flush(); };
        ResetButton.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Kembalikan semua pengaturan Lekuk ke bawaan?", "Lekuk",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _settings.Reset();
            Build();
        };
    }

    private void ShowStatus() => Status.Text = _settings.SaveFailed
        ? "Pengaturan berlaku, tetapi gagal disimpan. Periksa ruang disk atau izin folder."
        : "Perubahan langsung berlaku dan tersimpan otomatis.";

    private void Build()
    {
        var s = _settings.Current;
        Rows.Children.Clear();

        Header("Tampilan");
        Choice("Tema", [("Ikuti Windows", NotchTheme.Windows), ("Gelap", NotchTheme.Dark), ("Terang", NotchTheme.Light)],
            s.Theme, (x, v) => x.Theme = v);
        Choice("Warna aksen", [("Hijau", "#34C759"), ("Biru", "#0A84FF"), ("Jingga", "#FF9F0A"), ("Merah muda", "#FF6482"), ("Ungu", "#BF5AF2")],
            s.Accent, (x, v) => x.Accent = v);
        FrameworkElement? margin = null;
        Choice("Gaya", [("Menempel di tepi", NotchStyle.Attached), ("Melayang", NotchStyle.Floating)],
            s.Style, (x, v) => { x.Style = v; margin!.IsEnabled = v == NotchStyle.Floating; });
        margin = Range("Jarak dari tepi atas", 0, 24, 1, " px", s.TopMargin, (x, v) => x.TopMargin = v);
        margin.IsEnabled = s.Style == NotchStyle.Floating;
        Range("Tinggi saat tertutup", 28, 44, 1, " px", s.ClosedHeight, (x, v) => x.ClosedHeight = v);
        Range("Kepekatan latar", 40, 100, 5, "%", s.OpacityPercent, (x, v) => x.OpacityPercent = v);
        Choice("Ukuran", [.. AppSettings.ScaleChoices.Select(v => ($"{v}%", v))], s.ScalePercent, (x, v) => x.ScalePercent = v);

        Header("Bilah saat tertutup");
        Choice("Kiri", Slots, s.LeftSlot, (x, v) => x.LeftSlot = v);
        Choice("Tengah", Slots, s.CenterSlot, (x, v) => x.CenterSlot = v);
        Choice("Kanan", Slots, s.RightSlot, (x, v) => x.RightSlot = v);
        Choice("Cincin status", [("Tanpa cincin", StatusRing.None), ("Baterai", StatusRing.Battery)],
            s.Ring, (x, v) => x.Ring = v);

        Header("Interaksi");
        Choice("Buka dengan", [("Arahkan mouse", NotchTrigger.Hover), ("Klik", NotchTrigger.Click)],
            s.Trigger, (x, v) => x.Trigger = v);
        Toggle("Ingat halaman terakhir", s.RememberLastPage, (x, v) => x.RememberLastPage = v);
        Toggle("Sembunyikan saat aplikasi layar penuh", s.HideOnFullscreen, (x, v) => x.HideOnFullscreen = v);
        Choice("FPS animasi", [("Otomatis", (int?)null), .. AppSettings.FpsChoices.Select(v => ($"{v}", (int?)v))],
            s.Fps, (x, v) => x.Fps = v);

        Header("AI coding");
        var connect = new Button { Content = _ai.Connection == AiConnection.NotConnected ? "Hubungkan" : "Lepas" };
        connect.Click += (_, _) => AiConnectDialog.Toggle(_ai, this);
        Row("Claude Code: " + _ai.Connection switch
        {
            AiConnection.NotConnected => "belum terhubung",
            AiConnection.PortBusy => $"port {ClaudeHooks.Port} dipakai aplikasi lain",
            _ => "terhubung",
        }, connect, connect);
        Toggle("Tampilkan status di bilah tertutup", s.ShowAiInBar, (x, v) => x.ShowAiInBar = v);
        Toggle("Buka sebentar saat butuh izin atau jawaban", s.PeekWhenAttention, (x, v) => x.PeekWhenAttention = v);
        Toggle("Buka sebentar saat selesai atau gagal", s.PeekWhenDone, (x, v) => x.PeekWhenDone = v);
    }

    private void Header(string text) => Rows.Children.Add(new TextBlock
    {
        Text = text, FontSize = 20, FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, Rows.Children.Count == 0 ? 4 : 26, 0, 8),
    });

    private void Choice<T>(string label, (string Text, T Value)[] options, T current, Action<AppSettings, T> set)
    {
        var box = new ComboBox { Width = 210 };
        foreach (var option in options) box.Items.Add(option.Text);
        box.SelectedIndex = Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, current));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0) _settings.Update(s => set(s, options[box.SelectedIndex].Value));
        };
        Row(label, box, box);
    }

    private FrameworkElement Range(string label, int min, int max, int step, string unit, int current, Action<AppSettings, int> set)
    {
        var value = new TextBlock { Text = current + unit, Width = 50, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = current, Width = 160,
            TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += (_, e) =>
        {
            int v = (int)Math.Round(e.NewValue);
            value.Text = v + unit;
            _settings.Update(s => set(s, v));
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(slider);
        panel.Children.Add(value);
        return Row(label, panel, slider);
    }

    private void Toggle(string label, bool current, Action<AppSettings, bool> set)
    {
        var box = new CheckBox { IsChecked = current, MinWidth = 0 };
        box.Click += (_, _) => _settings.Update(s => set(s, box.IsChecked == true));
        Row(label, box, box);
    }

    private FrameworkElement Row(string label, UIElement editor, DependencyObject named)
    {
        AutomationProperties.SetName(named, label);
        var row = new DockPanel { MinHeight = 44 };
        DockPanel.SetDock(editor, Dock.Right);
        row.Children.Add(editor);
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Rows.Children.Add(row);
        return row;
    }
}
