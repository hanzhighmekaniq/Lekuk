using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Lekuk.App.Ui;

/// <summary>Pemberitahuan singkat dengan tombol urungkan, pengganti kotak konfirmasi hapus.</summary>
public sealed class UndoBar : Border
{
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(6) };

    public UndoBar()
    {
        Visibility = Visibility.Collapsed;
        VerticalAlignment = VerticalAlignment.Bottom;
        HorizontalAlignment = HorizontalAlignment.Center;
        CornerRadius = new CornerRadius(12);
        Padding = new Thickness(14, 4, 4, 4);
        SetResourceReference(BackgroundProperty, "Panel");
        SetResourceReference(BorderBrushProperty, "Track");
        BorderThickness = new Thickness(1);
        _hide.Tick += (_, _) => Hide();
    }

    public void Show(string text, Action undo)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var label = Make.Text(text, null, 13);
        label.MaxWidth = 280;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(label);
        var button = Make.Button(T("Urungkan"), () => { Hide(); undo(); });
        button.Margin = new Thickness(12, 0, 0, 0);
        row.Children.Add(button);
        Child = row;
        Visibility = Visibility.Visible;
        _hide.Stop();
        _hide.Start();
    }

    private void Hide()
    {
        _hide.Stop();
        Visibility = Visibility.Collapsed;
    }
}
