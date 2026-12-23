using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Lekuk.App.Ui;

/// <summary>Kolom ketik satu baris dengan tombol kirim; Enter dan tombolnya sama saja.</summary>
public sealed class EntryBox : Grid
{
    private readonly Button _send;

    public EntryBox()
    {
        Box = new TextBox { Padding = new Thickness(12, 10, 42, 10) };
        Box.SetResourceReference(StyleProperty, "Field");
        _send = Make.IconButton("\uE710", T("Tambah"), () => Submitted?.Invoke());
        _send.HorizontalAlignment = HorizontalAlignment.Right;
        _send.Margin = new Thickness(0, 0, 4, 0);
        _send.SetResourceReference(Control.ForegroundProperty, "Accent");
        _send.Show(false);
        Box.TextChanged += (_, _) =>
        {
            _send.Show(Box.Text.Length > 0);
            Changed?.Invoke();
        };
        Box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Submitted?.Invoke();
        };
        Children.Add(Box);
        Children.Add(_send);
    }

    public TextBox Box { get; }
    public string Text { get => Box.Text; set => Box.Text = value; }
    public event Action? Changed;
    public event Action? Submitted;

    public string Hint { set => Box.Tag = value; }
    public string Label { set => AutomationProperties.SetName(Box, value); }
}
