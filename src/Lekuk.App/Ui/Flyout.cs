using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>
/// Panel kecil yang menutup sendiri saat pengguna mengklik di luar. Jendela seperti Dock dan widget biasanya tidak mengambil fokus,
/// jadi selama panelnya terbuka jendela itu dipinjami fokus, lalu dikembalikan.
/// </summary>
public sealed class Flyout
{
    private readonly Popup _popup;
    private readonly StackPanel _panel = new();

    public Flyout(Window owner, double width)
    {
        Owner = owner;
        // Panel ini berdiri sendiri di luar jendelanya, jadi temanya disalin.
        var card = new Border { Child = _panel, Width = width, CornerRadius = new CornerRadius(14), Padding = new Thickness(8), BorderThickness = new Thickness(1), Margin = new Thickness(6) };
        Theme.Inherit(owner.Resources, card.Resources);
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Track");
        card.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        card.SetResourceReference(TextBlock.FontFamilyProperty, "TextFont");
        Card = card;
        _popup = new() { Child = card, PlacementTarget = owner, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade };
    }

    public Window Owner { get; }
    public Border Card { get; }
    public UIElementCollection Items => _panel.Children;
    public bool IsOpen => _popup.IsOpen;
    public event Action? Closed;

    public void OpenAtMouse()
    {
        _popup.Placement = PlacementMode.MousePoint;
        Open();
    }

    /// <summary>Di atas atau di bawah bagian jendela ini, di tengahnya.</summary>
    public void OpenBeside(Rect area, bool above)
    {
        _popup.Placement = PlacementMode.Custom;
        _popup.PlacementRectangle = area;
        _popup.CustomPopupPlacementCallback = (size, target, _) =>
        [
            new(new Point((target.Width - size.Width) / 2, above ? -size.Height : target.Height), PopupPrimaryAxis.Horizontal),
        ];
        Open();
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>Untuk pemeriksa tampilan: panelnya diserahkan ke sini, tidak dibuka di layar.</summary>
    internal static Action<Flyout>? Passive { get; set; }
    internal Border Detach() { _popup.Child = null; return Card; }

    private void Open()
    {
        if (Passive is not null) { Passive(this); return; }
        nint hwnd = new WindowInteropHelper(Owner).Handle, before = OverlayWindow.Foreground();
        bool borrowed = !OverlayWindow.IsActivatable(hwnd);
        if (borrowed) { OverlayWindow.SetActivatable(hwnd, true); Owner.Activate(); }
        Owner.Deactivated += OnLeave;
        Owner.PreviewKeyDown += OnKey;
        _popup.PreviewKeyDown += OnKey;
        _popup.Closed += (_, _) =>
        {
            Owner.Deactivated -= OnLeave;
            Owner.PreviewKeyDown -= OnKey;
            if (borrowed)
            {
                OverlayWindow.SetActivatable(hwnd, false);
                if (Owner.IsActive) OverlayWindow.Activate(before);
            }
            Closed?.Invoke();
        };
        _popup.IsOpen = true;
    }

    private void OnLeave(object? sender, EventArgs e) => Close();
    private void OnKey(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } }

    public void Title(string text)
    {
        var title = Make.Text(text, "Strong");
        (title.Margin, title.TextTrimming) = (new Thickness(8, 4, 8, 8), TextTrimming.CharacterEllipsis);
        Items.Add(title);
    }

    public void Note(string text)
    {
        var note = Make.Text(text, "Dim", 12.5);
        (note.TextWrapping, note.Margin) = (TextWrapping.Wrap, new Thickness(8, 2, 8, 8));
        Items.Add(note);
    }

    public void Line()
    {
        var line = new Border { Height = 1, Margin = new Thickness(8, 5, 8, 5) };
        line.SetResourceReference(Border.BackgroundProperty, "Track");
        Items.Add(line);
    }

    public void Rename(Button row, string label)
    {
        ((DockPanel)row.Content).Children.OfType<TextBlock>().Last().Text = label;
        AutomationProperties.SetName(row, label);
    }

    /// <summary>Keterangan redup di ujung kanan baris, misalnya pintasan keyboard.</summary>
    public void Hint(Button row, string text)
    {
        var hint = Make.Text(text, "Dim", 12);
        DockPanel.SetDock(hint, Dock.Right);
        ((DockPanel)row.Content).Children.Insert(0, hint);
    }

    /// <param name="keep">Panelnya tetap terbuka setelah diklik.</param>
    public Button Item(string icon, string label, Action run, bool keep = false)
    {
        var glyph = Make.Glyph(icon, 14);
        glyph.Width = 26;
        return Item(glyph, label, run, keep);
    }

    public Button Item(FrameworkElement icon, string label, Action run, bool keep = false)
    {
        var line = new DockPanel { Height = 32 };
        line.Children.Add(icon);
        line.Children.Add(new TextBlock { Text = label, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var button = Make.Clickable(line, () => { if (!keep) Close(); run(); }, "RowButton");
        button.Padding = new Thickness(4, 0, 4, 0);
        AutomationProperties.SetName(button, label);
        Items.Add(button);
        return button;
    }
}
