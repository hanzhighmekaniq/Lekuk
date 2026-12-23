using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Control;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Kartu petunjuk di bawah notch yang asli, satu per satu. Esc atau Lewati menutupnya kapan saja.</summary>
public sealed class TourWindow : Window
{
    private enum Spot { Closed, Pages, Pin, Settings, None }
    private sealed record Step(Spot At, string Title, string Text);

    private const double CardWidth = 348, Edge = 14;
    private readonly NotchWindow _notch;
    private readonly List<Step> _steps;
    private readonly TextBlock _title = Make.Text("", "Strong", 16), _text = Make.Text("", null, 13.5), _count = Make.Text("", "Dim", 12.5);
    private readonly Button _next, _skip;
    private readonly System.Windows.Shapes.Path _arrow = new() { Data = Geometry.Parse("M0,9 L9,0 L18,9 Z"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private int _step = -1;
    private nint _hwnd;

    public TourWindow(NotchWindow notch, AppSettings settings)
    {
        _notch = notch;
        (Title, WindowStyle, AllowsTransparency, Background, ResizeMode) = (T("Tur singkat"), WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, Topmost, SizeToContent, Width, UseLayoutRounding, WindowStartupLocation) = (false, true, SizeToContent.Height, CardWidth + 2 * Edge, true, WindowStartupLocation.Manual);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Lekuk;component/Ui/Implicit.xaml", UriKind.Relative) });
        Resources["KeyboardMode"] = true;
        SetResourceReference(FontFamilyProperty, "TextFont");
        SetResourceReference(ForegroundProperty, "Fg");
        FlowDirection = L.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        string search = Keys(HotkeyAction.Search), ask = Keys(HotkeyAction.AskAi), pin = Keys(HotkeyAction.PinNotch);
        _steps =
        [
            new(Spot.Closed, T("Ini notch Anda"), settings.Trigger == NotchTrigger.Hover ? T("Arahkan mouse ke notch di atas untuk membukanya.") : T("Klik notch di atas untuk membukanya.")),
            new(Spot.Pages, T("Pindah halaman"), T("Setiap ikon membuka halamannya. Urutan dan isinya bisa diatur di Pengaturan, bagian Halaman.")),
            new(Spot.Pin, T("Biarkan terbuka"), T("Klik ikon pin supaya notch tidak menutup sendiri. Klik sekali lagi untuk melepasnya.")),
        ];
        if (search.Length > 0 && ask.Length > 0) _steps.Add(new(Spot.None, T("Dari keyboard"), T("{0} untuk mencari, {1} untuk Tanya AI. Semua pintasan bisa diganti.", search, ask)));
        _steps.Add(new(Spot.Settings, T("Semua pengaturan"), T("Klik ikon roda gigi, atau klik kanan ikon Lekuk di dekat jam Windows. Tur ini bisa diulang dari bagian Umum.")));

        _text.TextWrapping = TextWrapping.Wrap;
        _text.Margin = new Thickness(0, 6, 0, 14);
        _next = Make.Button(T("Lanjut"), () => Go(_step + 1), true);
        _skip = Make.Button(T("Lewati"), Close);
        _next.IsDefault = true;
        (_skip.Background, _skip.Margin) = (Brushes.Transparent, new Thickness(0, 0, 6, 0));
        var foot = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_next, System.Windows.Controls.Dock.Right);
        DockPanel.SetDock(_skip, System.Windows.Controls.Dock.Right);
        foot.Children.Add(_next);
        foot.Children.Add(_skip);
        foot.Children.Add(_count);
        var card = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(18, 15, 14, 14), Margin = new Thickness(0, 8, 0, 0), BorderThickness = new Thickness(1), Child = new StackPanel { Children = { _title, _text, foot } } };
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Track");
        _arrow.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Panel");
        Content = new Grid { Margin = new Thickness(Edge, 0, Edge, Edge), Children = { card, _arrow } };

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        _notch.Controller.OpenChanged += OnOpenChanged;
        Closed += (_, _) => { _notch.Controller.OpenChanged -= OnOpenChanged; _notch.EndTour(); };

        string Keys(HotkeyAction action) => settings.Hotkeys.FirstOrDefault(k => k.Action == action && k.Enabled)?.Combo?.Display ?? "";
    }

    public void Begin()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        OverlayWindow.SetActivatable(_hwnd, true);
        Go(0);
        Show();
        Activate();
    }

    // Notch dibuka sendiri oleh pengguna: itu yang diminta langkah pertama.
    private void OnOpenChanged(bool open) { if (open && _step == 0) Go(1); }

    internal async void Go(int step)
    {
        if (step >= _steps.Count) { Close(); return; }
        _step = step;
        var now = _steps[step];
        (_title.Text, _text.Text) = (now.Title, now.Text);
        _count.Text = T("{0} dari {1}", step + 1, _steps.Count);
        _next.Content = step == _steps.Count - 1 ? T("Selesai") : T("Lanjut");
        _skip.Visibility = step == _steps.Count - 1 ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(this, $"{now.Title}. {now.Text}");
        var spot = now.At switch { Spot.Pages => _notch.NavScroll, Spot.Pin => _notch.PinButton, Spot.Settings => (FrameworkElement)_notch.SettingsButton, _ => null };
        _notch.ShowForTour(now.At != Spot.Closed, spot);
        Place(spot);
        await Task.Delay(480); // setelah notch selesai membuka atau berganti ukuran
        if (_step == step && IsLoaded) Place(spot);
    }

    private void Place(FrameworkElement? spot)
    {
        if (Fixed is { } at) { OverlayWindow.Move(_hwnd, at.X, at.Y); PointAt(CardWidth / 2); return; }
        var (center, bottom, dpi) = _notch.Below();
        double left = center / dpi - ActualOrPlanned / 2;
        OverlayWindow.MoveTopmost(_hwnd, (int)Math.Round(left * dpi), (int)Math.Round(bottom + 8 * dpi));
        double target = spot is not null && spot.IsVisible ? spot.PointToScreen(new Point(Math.Min(spot.ActualWidth, 560) / 2, 0)).X / dpi : center / dpi;
        PointAt(target - left - Edge);
    }

    /// <summary>Letak tetap, untuk pemeriksa tampilan.</summary>
    internal (int X, int Y)? Fixed { get; init; }
    private double ActualOrPlanned => ActualWidth > 0 ? ActualWidth : Width;

    private void PointAt(double x) => _arrow.Margin = new Thickness(Math.Clamp(x - 9, 18, CardWidth - 36), 0, 0, 0);
}
