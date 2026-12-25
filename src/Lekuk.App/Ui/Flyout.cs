using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>
/// Panel kecil yang menutup sendiri saat pengguna mengklik di luar. Jendela seperti Dock dan widget biasanya tidak mengambil fokus,
/// jadi selama panelnya terbuka jendela itu dipinjami fokus, lalu dikembalikan.
/// </summary>
public sealed class Flyout
{
    private static readonly List<Flyout> Shown = [];
    private readonly Popup _popup;
    private readonly StackPanel _panel = new() { Focusable = true, FocusVisualStyle = null };
    private nint _before;
    private bool _borrowed;
    private IInputElement? _focus;

    public Flyout(Window owner, double width)
    {
        Owner = owner;
        // Panel ini berdiri sendiri di luar jendelanya, jadi temanya disalin.
        var card = new Border { Child = _panel, Width = width, CornerRadius = new CornerRadius(14), Padding = new Thickness(8), BorderThickness = new Thickness(1), Margin = new Thickness(6) };
        Theme.Inherit(owner.Resources, card.Resources);
        card.Resources["KeyboardMode"] = true;
        KeyboardNavigation.SetDirectionalNavigation(_panel, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(_panel, KeyboardNavigationMode.Cycle);
        card.SetResourceReference(Border.BackgroundProperty, "Panel");
        card.SetResourceReference(Border.BorderBrushProperty, "Track");
        card.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        card.SetResourceReference(TextBlock.FontFamilyProperty, "TextFont");
        Card = card.Reads();
        _popup = new() { Child = card, PlacementTarget = owner, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade };
    }

    public Window Owner { get; }
    public Border Card { get; }
    public UIElementCollection Items => _panel.Children;
    public bool IsOpen => _popup.IsOpen;
    public event Action? Closed;

    /// <summary>Panel yang sedang terbuka milik jendela ini.</summary>
    public static Flyout? On(Window owner) => Shown.Find(f => f.Owner == owner);

    public void OpenAtMouse()
    {
        _popup.Placement = PlacementMode.MousePoint;
        Open();
    }

    /// <summary>Di atas atau di bawah bagian jendela ini, di tengahnya.</summary>
    public void OpenBeside(Rect area, bool above)
    {
        var slide = new System.Windows.Media.TranslateTransform();
        Card.RenderTransform = slide;
        _popup.Opened += (_, _) => slide.Play(System.Windows.Media.TranslateTransform.YProperty, 0, 210, Motion.Spring, from: above ? 9 : -9);
        _popup.Placement = PlacementMode.Custom;
        _popup.PlacementRectangle = area;
        _popup.CustomPopupPlacementCallback = (size, target, _) =>
        [
            new(new Point((target.Width - size.Width) / 2, above ? -size.Height : target.Height), PopupPrimaryAxis.Horizontal),
        ];
        Open();
    }

    public void Close() => _popup.IsOpen = false;

    /// <summary>Memindahkan fokus ke baris pertama, misalnya setelah isinya diganti.</summary>
    public void FocusFirst() => _panel.Dispatcher.BeginInvoke(() => { if (IsOpen) _panel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }, DispatcherPriority.Input);

    /// <summary>Untuk pemeriksa tampilan: panelnya diserahkan ke sini, tidak dibuka di layar.</summary>
    internal static Action<Flyout>? Passive { get; set; }
    internal Border Detach() { _popup.Child = null; return Card; }

    private void Open()
    {
        if (Passive is not null) { Passive(this); return; }
        On(Owner)?.Close();
        nint hwnd = new WindowInteropHelper(Owner).Handle;
        (_before, _borrowed, _focus) = (OverlayWindow.Foreground(), !OverlayWindow.IsActivatable(hwnd), Keyboard.FocusedElement);
        bool keyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        if (_borrowed) { OverlayWindow.SetActivatable(hwnd, true); Owner.Activate(); }
        Owner.Deactivated += OnLeave;
        Owner.PreviewKeyDown += OnKey;
        _popup.PreviewKeyDown += OnKey;
        _popup.Closed += (_, _) => Closed?.Invoke();
        Shown.Add(this);
        _popup.IsOpen = true;
        // Popup.Closed baru datang setelah panelnya selesai memudar. Fokus harus kembali saat itu juga: sebelum perintah barisnya berjalan, dan sebelum panel lain dibuka.
        var state = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Popup.IsOpenProperty, typeof(Popup));
        state.AddValueChanged(_popup, Watch);
        // Dengan mouse belum ada baris yang disorot, tetapi panah langsung bekerja.
        if (keyboard) FocusFirst(); else _panel.Dispatcher.BeginInvoke(() => { if (IsOpen) _panel.Focus(); }, DispatcherPriority.Input);

        void Watch(object? sender, EventArgs e)
        {
            if (_popup.IsOpen) return;
            state.RemoveValueChanged(_popup, Watch);
            HandBack(hwnd);
        }
    }

    private void HandBack(nint hwnd)
    {
        Shown.Remove(this);
        Owner.Deactivated -= OnLeave;
        Owner.PreviewKeyDown -= OnKey;
        if (_borrowed)
        {
            OverlayWindow.SetActivatable(hwnd, false);
            if (Owner.IsActive) AppWindows.HandBack(_before);
        }
        else if (Owner.IsActive && _focus is not null) Keyboard.Focus(_focus);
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
        Button button = null!;
        button = Make.Clickable(line, () =>
        {
            bool keyboard = button.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            if (!keep) Close();
            run();
            if (keep && keyboard && !_panel.Children.Contains(button)) FocusFirst(); // isinya diganti dengan submenu
        }, "RowButton");
        button.Padding = new Thickness(4, 0, 4, 0);
        AutomationProperties.SetName(button, label);
        Items.Add(button);
        return button;
    }
}
