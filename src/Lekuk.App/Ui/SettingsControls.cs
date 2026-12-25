using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Sakelar dengan ambang seret. Klik, spasi, dan otomasi tetap lewat CheckBox.</summary>
public sealed class SettingsSwitch : CheckBox
{
    private const double Travel = 20;
    private readonly TranslateTransform _position = new();
    private readonly ScaleTransform _scale = new();
    private Border? _light;
    private double? _down;
    private bool _dragging;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _light = GetTemplateChild("Light") as Border;
        if (GetTemplateChild("Ball") is Border ball)
            ball.RenderTransform = new TransformGroup { Children = { _scale, _position } };
        Settle(false);
    }

    protected override void OnChecked(RoutedEventArgs e) { Settle(IsLoaded); base.OnChecked(e); }
    protected override void OnUnchecked(RoutedEventArgs e) { Settle(IsLoaded); base.OnUnchecked(e); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsMouseCaptured) return;
        _down = e.GetPosition(this).X;
        Motion.Press(_scale, 1.13, 0.94);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_down is not double start || !IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        double dx = e.GetPosition(this).X - start;
        if (!_dragging && Math.Abs(dx) < SystemParameters.MinimumHorizontalDragDistance) return;
        _dragging = true;
        double x = Math.Clamp((IsChecked == true ? Travel : 0) + dx, 0, Travel);
        MoveTo(x, false);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_dragging) { base.OnMouseLeftButtonUp(e); return; }
        bool next = _position.X >= Travel / 2;
        e.Handled = true;
        ReleaseMouseCapture();
        if (next != IsChecked) OnClick();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _down = null;
        _dragging = false;
        Settle(IsLoaded);
    }

    private void Settle(bool animate)
    {
        MoveTo(IsChecked == true ? Travel : 0, animate);
        if (animate) Motion.Release(_scale);
    }

    private void MoveTo(double x, bool animate)
    {
        if (_light is null) return;
        if (animate && Motion.IsOn)
        {
            _position.Play(TranslateTransform.XProperty, x, 300, Motion.Spring);
            _light.Play(OpacityProperty, x / Travel, 145);
        }
        else
        {
            _position.BeginAnimation(TranslateTransform.XProperty, null);
            _light.BeginAnimation(OpacityProperty, null);
            _position.X = x;
            _light.Opacity = x / Travel;
        }
    }
}

/// <summary>Beri label ruang untuk dibaca. Editor yang lebar pindah ke bawah pada jendela sempit.</summary>
internal sealed class SettingsPair : Panel
{
    private const double Gap = 18;
    private bool _stack;

    public SettingsPair(UIElement label, UIElement editor)
    {
        Children.Add(label);
        Children.Add(editor);
        MinHeight = 48;
    }

    public UIElement Editor => Children[1];

    protected override Size MeasureOverride(Size available)
    {
        var label = Children[0];
        var editor = Editor;
        editor.Measure(new Size(available.Width, double.PositiveInfinity));
        var size = editor.DesiredSize;
        _stack = size.Width > available.Width - 155 && size.Width > available.Width * 0.55;
        double width = _stack ? available.Width : Math.Max(0, available.Width - size.Width - Gap);
        label.Measure(new Size(width, double.PositiveInfinity));
        double height = _stack ? label.DesiredSize.Height + 7 + size.Height + 20 : Math.Max(label.DesiredSize.Height + 18, size.Height + 14);
        return new Size(double.IsFinite(available.Width) ? available.Width : label.DesiredSize.Width + size.Width + Gap, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var label = Children[0];
        var size = Editor.DesiredSize;
        label.Arrange(new Rect(0, _stack ? 9 : (final.Height - label.DesiredSize.Height) / 2,
            _stack ? final.Width : Math.Max(0, final.Width - size.Width - Gap), label.DesiredSize.Height));
        Editor.Arrange(new Rect(_stack ? 0 : Math.Max(0, final.Width - size.Width),
            _stack ? 16 + label.DesiredSize.Height : (final.Height - size.Height) / 2, size.Width, size.Height));
        return final;
    }
}
