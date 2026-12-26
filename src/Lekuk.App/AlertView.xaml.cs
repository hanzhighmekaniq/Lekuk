using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App;

public partial class AlertView : UserControl
{
    private Action? _done, _clicked;

    public AlertView()
    {
        InitializeComponent();
        Dismiss.Click += (_, _) => _done?.Invoke();
        Whole.Click += (_, e) => { e.Handled = true; InvokeCard(); };
    }

    internal void InvokeCard()
    {
        var run = _clicked;
        _done?.Invoke();
        run?.Invoke();
    }

    public Size PageSize { get; private set; }

    public void Show(Alert alert, AlertStyle style, Action done)
    {
        _done = done;
        Visibility = Visibility.Visible; // yang tersembunyi selalu berukuran nol
        bool line = style == AlertStyle.Line && alert.Actions.Count == 0;
        (_clicked, AppIcon.Source) = (alert.Clicked, null);
        Whole.Show(alert.Clicked is not null || alert.Actions.Count == 0);
        AutomationProperties.SetName(Whole, alert.Title);
        Icon.Text = alert.IconTarget is null ? alert.Icon : "";
        if (alert.IconTarget is { } target) Make.LoadIcon(AppIcon, target, 56);
        Icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        if (alert.Warn) Icon.Foreground = Theme.Orange;
        Picture.ImageSource = alert.Picture ?? (alert.ImagePath is { } path && File.Exists(path) ? Images.Decode(File.ReadAllBytes(path), 120) : null);
        Title.Text = line && alert.Body.Length > 0 ? $"{alert.Title}  ·  {alert.Body}" : alert.Title;
        Body.Text = alert.Body;
        Body.Visibility = !line && alert.Body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Badge.Width = Badge.Height = line ? 30 : 44;
        if (alert.Picture is { } shot && !line) (Badge.Width, Badge.Height) = (Math.Clamp(58 * shot.Width / Math.Max(1, shot.Height), 44, 104), 58);
        AppIcon.Width = AppIcon.Height = line ? 20 : 28;
        Icon.FontSize = line ? 15 : 20;

        Actions.Children.Clear();
        Actions.Visibility = alert.Actions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var action in alert.Actions)
        {
            var button = new Button { Content = action.Label, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(12, 6, 12, 6) };
            button.SetResourceReference(StyleProperty, Actions.Children.Count == 0 ? "PrimaryButton" : "SoftButton");
            button.Click += (_, _) => { action.Run(); _done?.Invoke(); };
            Actions.Children.Add(button);
        }

        Measure(new Size(NotchRules.PanelWidth, double.PositiveInfinity));
        PageSize = new(NotchRules.PanelWidth, Math.Ceiling(Math.Max(line ? 58 : 76, DesiredSize.Height)));
    }
}
