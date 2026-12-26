using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Widgets;
using Lekuk.Windows;

namespace Lekuk.App.Widgets;

/// <summary>Satu widget di desktop: bisa digeser, diklik, dan diatur lewat klik kanan.</summary>
public sealed class WidgetWindow : Window
{
    private readonly AppServices _app;
    private readonly WidgetCard _card;
    private Widget _widget;
    private nint _hwnd;
    private bool _raised, _editing;

    public WidgetWindow(AppServices app, Widget widget)
    {
        (_app, _widget) = (app, widget);
        (WindowStyle, AllowsTransparency, Background, ResizeMode) = (WindowStyle.None, true, Brushes.Transparent, ResizeMode.NoResize);
        (ShowInTaskbar, ShowActivated, UseLayoutRounding, WindowStartupLocation) = (false, false, true, WindowStartupLocation.Manual);
        SetResourceReference(FontFamilyProperty, "TextFont");
        Content = _card = new WidgetCard(app) { Edit = BeginEdit };
        MouseLeftButtonDown += OnPress;
        MouseRightButtonUp += (_, e) => { e.Handled = true; WidgetMenu.Open(_app, this, _widget); };
        // Mengetik atau membuka menu membawa widget ke paling depan; sesudahnya kembali ke belakang notch dan panel.
        Deactivated += (_, _) => { EndEdit(); ApplyLevel(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && _editing) { e.Handled = true; EndEdit(); } };
        Rebuild();
    }

    public bool IsBehindDesktop => _hwnd != 0 && ForegroundWatch.IsBehindDesktop(_hwnd);

    private bool OnTop => _app.Settings.Current.WidgetsOnTop;

    public void Open()
    {
        // Ditaruh dulu di tempatnya, baru ditampilkan, supaya tidak tampak melompat.
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakeOverlay(_hwnd);
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnMessage);
        Guard.Keep(this);
        Place();
        var grow = new ScaleTransform();
        (_card.RenderTransform, _card.RenderTransformOrigin) = (grow, new Point(0.5, 0.5));
        UpdateVisibility();
        ApplyLevel();
        if (!IsVisible || !Motion.IsOn) return;
        _card.Play(OpacityProperty, 1, 220, from: 0);
        grow.Play(ScaleTransform.ScaleXProperty, 1, 340, Motion.Spring, from: 0.92);
        grow.Play(ScaleTransform.ScaleYProperty, 1, 340, Motion.Spring, from: 0.92);
    }

    /// <summary>Mengecil dan memudar dulu, baru ditutup.</summary>
    public void Leave()
    {
        if (!IsVisible || !Motion.IsOn) { Close(); return; }
        IsHitTestVisible = false;
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
        _card.RenderTransform.Play(ScaleTransform.ScaleXProperty, 0.92, 170, ease);
        _card.RenderTransform.Play(ScaleTransform.ScaleYProperty, 0.92, 170, ease);
        _card.Play(OpacityProperty, 0, 170, done: Close);
    }

    /// <summary>Menerapkan pengaturan terbaru; isinya hanya dibangun ulang bila memang berubah.</summary>
    public void Apply(Widget widget)
    {
        bool moved = (widget.X, widget.Y, widget.Monitor) != (_widget.X, _widget.Y, _widget.Monitor);
        // Catatan yang baru tersimpan hanya memberi nomor; isinya sudah tampil.
        bool changed = (widget with { X = _widget.X, Y = _widget.Y, Monitor = _widget.Monitor, Note = _widget.Note }) != _widget;
        _widget = widget;
        if (changed) Rebuild(); else _card.Paint(widget);
        if (moved || changed) Place();
        UpdateVisibility();
        ApplyLevel();
        Refresh();
    }

    public void Rebuild()
    {
        Title = T("Widget {0}", T(WidgetText.Name(_widget.Kind)));
        (Width, Height) = WidgetGrid.Size(_widget.Size);
        _card.Show(_widget);
    }

    public WidgetKind Kind => _widget.Kind;
    public void Refresh() { if (IsVisible) _card.View?.Refresh(); }

    public void UpdateVisibility()
    {
        bool hide = OnTop && _app.IsFullscreen;
        if (hide == IsVisible) { if (hide) Hide(); else { Show(); _card.View?.Refresh(); } }
    }

    /// <summary>Selama desktop dinaikkan Windows, widget ikut dinaikkan supaya tetap terlihat.</summary>
    public void Raise(bool raised)
    {
        _raised = raised;
        ApplyLevel();
    }

    public void Place()
    {
        if (_hwnd == 0) return;
        var areas = DisplayInfo.WorkAreas();
        if (areas.Count == 0) return;
        // Monitor yang dilepas: tampil sementara di layar utama; posisi aslinya tetap tersimpan.
        var area = areas.FirstOrDefault(a => a.Device == _widget.Monitor);
        if (area.Scale == 0) area = areas.FirstOrDefault(a => a.IsPrimary) is { Scale: > 0 } main ? main : areas[0];
        var (x, y) = WidgetGrid.Place(_widget.X, _widget.Y, _widget.Size, area.Width / area.Scale, area.Height / area.Scale, 0, false);
        OverlayWindow.Move(_hwnd, area.Left + (int)Math.Round(x * area.Scale), area.Top + (int)Math.Round(y * area.Scale));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (Mouse.LeftButton != MouseButtonState.Pressed) Dispatcher.BeginInvoke(Place);
    }

    private void ApplyLevel()
    {
        if (_hwnd == 0) return;
        if (OnTop || _raised) { if (!_editing) OverlayWindow.SetLowestTopmost(_hwnd); return; }
        OverlayWindow.SetTopmost(_hwnd, false);
        if (!_editing) OverlayWindow.SendToBottom(_hwnd);
    }

    private nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        const int WindowPosChanging = 0x46;
        if (message == WindowPosChanging && !OnTop && !_raised && !_editing) OverlayWindow.KeepAtBottom(l);
        return 0;
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (_editing || Mouse.LeftButton != MouseButtonState.Pressed) return;
        if (_app.Settings.Current.WidgetsLocked) { Tap(); return; }
        var before = OverlayWindow.Position(_hwnd);
        DragMove(); // kembali saat tombol mouse dilepas
        var after = OverlayWindow.Position(_hwnd);
        if (Math.Abs(after.X - before.X) + Math.Abs(after.Y - before.Y) < 5)
        {
            OverlayWindow.Move(_hwnd, before.X, before.Y);
            Tap();
        }
        else PutDown(after.X, after.Y);
    }

    private void Tap()
    {
        if (_card.View is not { } view || view.OnTap()) return;
        if (view.Page is { } page) _app.OpenPage(page);
    }

    /// <summary>Menyimpan tempat baru setelah digeser.</summary>
    private void PutDown(int left, int top)
    {
        var areas = DisplayInfo.WorkAreas();
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double centerX = left + Width * scale / 2, centerY = top + Height * scale / 2;
        var area = areas.MinBy(a => Distance(centerX, a.Left, a.Width) + Distance(centerY, a.Top, a.Height));
        var s = _app.Settings.Current;
        var (x, y) = WidgetGrid.Place((left - area.Left) / area.Scale, (top - area.Top) / area.Scale, _widget.Size, area.Width / area.Scale, area.Height / area.Scale, s.WidgetMargin, s.WidgetsSnap);
        WidgetHost.Change(_app, _widget.Id, w => w with { X = x, Y = y, Monitor = area.IsPrimary ? "" : area.Device });
        Place(); // juga saat tujuannya sama dengan tempat semula

        static double Distance(double at, double start, double length) => at < start ? start - at : at > start + length ? at - start - length : 0;
    }

    private void BeginEdit(TextBox box)
    {
        _editing = true;
        OverlayWindow.SetActivatable(_hwnd, true);
        Activate();
        box.Focus();
        box.CaretIndex = box.Text.Length;
    }

    private void EndEdit()
    {
        if (!_editing) return;
        _editing = false;
        _card.View?.OnEditEnd();
        Keyboard.ClearFocus();
        OverlayWindow.SetActivatable(_hwnd, false);
        ApplyLevel();
    }
}

/// <summary>Kartu berisi satu widget; dipakai di desktop dan sebagai pratinjau di galeri.</summary>
public sealed class WidgetCard : Border
{
    private static readonly Brush Ink = Frozen(0xFF, 0x1C, 0x1C, 0x1E), InkDim = Frozen(0xB4, 0, 0, 0), InkFaint = Frozen(0x8C, 0, 0, 0), InkSoft = Frozen(0x1C, 0, 0, 0), InkTrack = Frozen(0x2C, 0, 0, 0), Paper = Frozen(0xFF, 0xFF, 0xFF, 0xFF);
    private readonly AppServices _app;

    public WidgetCard(AppServices app)
    {
        _app = app;
        CornerRadius = new CornerRadius(22);
        this.Reads();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
        SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        SetResourceReference(TextBlock.FontFamilyProperty, "TextFont");
    }

    public WidgetView? View { get; private set; }
    public Action<TextBox> Edit { get; init; } = _ => { };

    public void Show(Widget widget)
    {
        View = WidgetView.Create(_app, widget);
        View.Edit = Edit;
        Child = View;
        Paint(widget);
        View.Refresh();
    }

    public void Paint(Widget widget)
    {
        bool colored = widget.Color.Length > 0 && WidgetGrid.TakesColor(widget.Kind);
        double opacity = _app.Settings.Current.WidgetOpacity / 100.0;
        if (View is { HasSurface: false }) Background = Frozen(1, 0, 0, 0); // hampir tembus pandang, tetapi masih bisa dipegang
        else
        {
            var color = colored ? (Color)ColorConverter.ConvertFromString(widget.Color) : Theme.IsLight ? Color.FromRgb(0xF7, 0xF7, 0xF9) : Color.FromRgb(0x10, 0x10, 0x13);
            Background = Frozen((byte)Math.Max(1, Math.Round(255 * opacity)), color.R, color.G, color.B);
        }
        if (Resources.Contains("Fg") == colored) return;
        (string Key, Brush Brush)[] inks = [ ("Fg", Ink), ("FgDim", InkDim), ("FgFaint", InkFaint), ("Soft", InkSoft), ("Faint", InkSoft), ("Hover", InkSoft), ("Track", InkTrack), ("Accent", Ink), ("AccentText", Ink), ("OnAccent", Paper)];
        foreach (var (key, brush) in inks)
            if (colored) Resources[key] = brush; else Resources.Remove(key);
    }

    private static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
