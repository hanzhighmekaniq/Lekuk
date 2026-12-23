using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App;

public partial class AlertView : UserControl
{
    private Action? _done;

    public AlertView()
    {
        InitializeComponent();
        Dismiss.Click += (_, _) => _done?.Invoke();
    }

    public Size PageSize { get; private set; }

    public void Show(Alert alert, AlertStyle style, Action done)
    {
        _done = done;
        Visibility = Visibility.Visible; // yang tersembunyi selalu berukuran nol
        bool line = style == AlertStyle.Line && alert.Actions.Count == 0;
        Icon.Text = alert.Icon;
        Picture.ImageSource = alert.ImagePath is { } path && File.Exists(path) ? Images.Decode(File.ReadAllBytes(path), 120) : null;
        Title.Text = line && alert.Body.Length > 0 ? $"{alert.Title}  ·  {alert.Body}" : alert.Title;
        Body.Text = alert.Body;
        Body.Visibility = !line && alert.Body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Badge.Width = Badge.Height = line ? 30 : 44;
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

        Measure(new Size(460, double.PositiveInfinity));
        PageSize = new(460, Math.Ceiling(Math.Max(line ? 58 : 76, DesiredSize.Height)));
    }
}
