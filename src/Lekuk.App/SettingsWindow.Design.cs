using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private StackPanel? _group;
    private readonly List<FrameworkElement> _shown = [];
    private (bool Light, string Accent, bool Contrast)? _palette;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Palet sudah disiapkan sebelum Windows membuat bingkai jendela.
        ApplyTitleBar();
    }

    private void ApplyTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0 || _palette is not { } palette) return;
        if (palette.Contrast)
        {
            OverlayWindow.SetTitleBar(hwnd, false, null, null, null);
            return;
        }

        var desk = ((LinearGradientBrush)Resources["Desk"]).GradientStops[0].Color;
        var ink = ((SolidColorBrush)Resources[IsActive ? "Ink" : "Muted"]).Color;
        var accent = Rgb.Parse(palette.Accent);
        var top = new Rgb(desk.R, desk.G, desk.B).Mix(accent, IsActive ? 0.055 : 0.025);
        var text = new Rgb(ink.R, ink.G, ink.B);
        var edge = top.Mix(text, IsActive ? 0.17 : 0.09);
        OverlayWindow.SetTitleBar(hwnd, !palette.Light, top, text, edge);
    }

    // Permukaan pengaturan mengikuti terang/gelap Lekuk, tetapi selalu cukup pekat untuk dibaca.
    private void ApplyPalette()
    {
        bool light = Theme.IsLight, contrast = SystemParameters.HighContrast;
        string accent = _settings.Current.Accent;
        if (_palette == (light, accent, contrast)) return;
        _palette = (light, accent, contrast);
        ThemeMode = contrast ? ThemeMode.System : light ? ThemeMode.Light : ThemeMode.Dark;

        Color Pick(string dark, string pale) => (Color)ColorConverter.ConvertFromString(light ? pale : dark);
        void Put(string key, Brush brush, Brush accessible)
        {
            if (brush.CanFreeze) brush.Freeze();
            Resources[key] = contrast ? accessible : brush;
        }
        void Solid(string key, string dark, string pale, Brush accessible) =>
            Put(key, new SolidColorBrush(Pick(dark, pale)), accessible);
        var color = (Color)ColorConverter.ConvertFromString(accent);
        var fitted = Rgb.Parse(accent);
        var ground = Rgb.Parse(light ? "#ECF0F5" : "#30343C");
        var goal = Rgb.Parse(light ? "#000000" : "#FFFFFF");
        while (fitted.Contrast(ground) < 4.5) fitted = fitted.Mix(goal, 0.1);
        var paper = SystemColors.WindowBrush;
        var ink = SystemColors.WindowTextBrush;
        var edge = SystemColors.ActiveBorderBrush;
        Solid("Ink", "#F6F7FA", "#181C24", ink);
        Solid("Muted", "#B9BFCB", "#535D6D", ink);
        Solid("AccentMark", fitted.ToString(), fitted.ToString(), SystemColors.HighlightBrush);
        Solid("Hairline", "#1BFFFFFF", "#1C15223B", edge);
        Solid("SwitchOff", "#696E79", "#A1A8B5", SystemColors.GrayTextBrush);
        Solid("SwitchHover", "#858A94", "#848E9D", SystemColors.GrayTextBrush);
        Solid("FieldFill", "#5806070E", "#B3FFFFFF", paper);
        Solid("MenuFill", "#30343D", "#FEFEFF", paper);
        Solid("StatusFill", "#5915171D", "#55FFFFFF", paper);
        Solid("Wash", "#15FFFFFF", "#10091C38", SystemColors.ControlBrush);
        Color Tint(byte a) => Color.FromArgb(a, color.R, color.G, color.B);
        Put("SelectionEdge", new SolidColorBrush(Tint(light ? (byte)140 : (byte)84)), SystemColors.HighlightBrush);
        Put("Selection", new LinearGradientBrush(Tint(65), Tint(27), 25), paper);
        Put("Reflection", new RadialGradientBrush(Tint(light ? (byte)29 : (byte)30), Tint(0))
        {
            Center = new(0.84, -0.08), GradientOrigin = new(0.84, -0.08), RadiusX = 0.68, RadiusY = 0.5,
        }, Brushes.Transparent);
        Resources["ControlStrongStrokeColorDefaultBrush"] = Resources["Muted"];
        Resources["TextFillColorPrimaryBrush"] = Resources["Ink"];
        Resources["AccentFillColorDefaultBrush"] = Resources["AccentMark"];
        Put("Rim", new LinearGradientBrush(Pick("#35FFFFFF", "#23162440"), Pick("#12FFFFFF", "#27162440"), 90), edge);
        Put("Sheet", new LinearGradientBrush(Pick("#14FFFFFF", "#FCFFFFFF"), Pick("#0DFFFFFF", "#CFFFFFFF"), 80), paper);
        Put("ButtonFill", new LinearGradientBrush(Pick("#20FFFFFF", "#FFFFFFFF"), Pick("#15FFFFFF", "#EBF2F4F9"), 90), SystemColors.ControlBrush);
        Put("Desk", new LinearGradientBrush(Pick("#1D222B", "#E9EFF7"), Pick("#131418", "#F5F6F9"), 65), paper);
        var sidebar = new LinearGradientBrush { StartPoint = new(0.1, 0), EndPoint = new(0.55, 1) };
        sidebar.GradientStops.Add(new(Tint(light ? (byte)31 : (byte)38), 0));
        sidebar.GradientStops.Add(new(Pick("#192E3543", "#75FFFFFF"), 0.45));
        sidebar.GradientStops.Add(new(Pick("#463F4659", "#B7E5EAF3"), 1));
        Put("Sidebar", sidebar, paper);
        if (contrast) Resources["Accent"] = SystemColors.HighlightBrush;
        else Resources.Remove("Accent");
        ApplyTitleBar();
    }

    // Urutannya mengikuti SectionTitles, memakai keluarga ikon yang sama dengan halaman notch.
    private static readonly (string Glyph, string Color)[] SectionIcons =
    [
        ("\uE713", "#74839A"),
        ("\uE790", "#7652DD"), ("\uE8A1", "#277DCF"), ("\uE8A9", "#465FD6"), ("\uE80F", "#E37A20"), ("\uE7C9", "#B24EA6"),
        ("\uE7F4", "#168EBC"), ("\uE700", "#387CDF"), ("\uE80A", "#446CDD"), ("\uE7F8", "#8053D9"),
        ("\uECA5", "#258D75"), ("\uE91B", "#3579CD"), ("\uE708", "#6152CE"),
        ("\uE9E9", "#687990"), ("\uE995", "#1886CC"), ("\uE765", "#73788C"), ("\uE722", "#9761BE"),
        ("\uE91C", "#DA4858"), ("\uEA8F", "#CB682F"),
        ("\uE916", "#DF7524"), ("\uE9D5", "#168A68"), ("\uE787", "#D8414D"), ("\uE823", "#118F7F"), ("\uE753", "#108BCA"),
        ("\uE8C8", "#4081CE"), ("\uE8D6", "#E24666"), ("\uE90F", "#71788D"), ("\uE8F2", "#0D967B"),
        ("\uE943", "#B7603C"), ("\uE946", "#337BD5"),
    ];

    private static Border Tile(string glyph, string color, double size)
    {
        var c = Rgb.Parse(color);
        var top = c.Mix(new(255, 255, 255), 0.23);
        var brush = new LinearGradientBrush(Color.FromRgb(top.R, top.G, top.B), Color.FromRgb(c.R, c.G, c.B), 80);
        brush.Freeze();
        return new Border
        {
            Width = size, Height = size, CornerRadius = new(size * 0.28), Background = brush,
            Margin = new(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = glyph, FontFamily = (FontFamily)Application.Current.Resources["Icons"],
                Foreground = Brushes.White, FontSize = size * 0.61, FontWeight = FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    private static ListBoxItem MenuItem(Target target)
    {
        string section = T(SectionTitles[target.Section]);
        var (glyph, color) = SectionIcons[target.Section];
        var line = new DockPanel();
        line.Children.Add(Tile(glyph, color, 23));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = target.Row ?? section, TextWrapping = TextWrapping.Wrap });
        if (target.Row is not null)
        {
            var hint = new TextBlock { Text = section, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            hint.Tint("Muted");
            text.Children.Add(hint);
        }
        line.Children.Add(text);
        var item = new ListBoxItem { Content = line, Tag = target };
        AutomationProperties.SetName(item, target.Row is null ? section : $"{target.Row}, {section}");
        return item;
    }

    private void Header(string text)
    {
        string title = T(text);
        if (_into is not null) { _into.Children.Add(new TextBlock { Tag = title }); return; }
        bool first = _group is null;
        if (!first || title != SectionTitle.Text)
        {
            var heading = new TextBlock
            {
                Text = title, Tag = title, FontSize = 16, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, Margin = new(3, first ? 0 : 22, 0, 9),
            };
            RowsPanel.Children.Add(heading);
            _shown.Add(heading);
        }
        _group = new StackPanel();
        var sheet = new Border { Child = _group, CornerRadius = new(15), BorderThickness = new(1), Padding = new(17, 4, 17, 4) };
        sheet.SetResourceReference(Border.BackgroundProperty, "Sheet");
        sheet.SetResourceReference(Border.BorderBrushProperty, "Rim");
        RowsPanel.Children.Add(sheet);
    }

    private void Note(string text)
    {
        var hint = new TextBlock
        {
            Text = T(text), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 620,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, Rows.Children.Count == 0 ? 9 : 0, 0, 11),
        };
        hint.Tint("Muted");
        Rows.Children.Add(hint);
    }

    private FrameworkElement Row(string label, UIElement editor, DependencyObject named, string? note = null, UIElement? leading = null)
    {
        label = T(label);
        if (named != Rows) AutomationProperties.SetName(named, label);
        var name = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap };
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (note is not null)
        {
            name.FontWeight = FontWeights.SemiBold;
            var hint = new TextBlock { Text = T(note), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 0) };
            hint.Tint("Muted");
            lines.Children.Add(hint);
        }
        var caption = new DockPanel();
        if (leading is not null) caption.Children.Add(leading);
        caption.Children.Add(lines);
        var pair = new SettingsPair(caption, editor);
        var row = new Border { Tag = label, Child = pair, BorderThickness = new(0, Rows.Children.Count == 0 ? 0 : 1, 0, 0) };
        row.SetResourceReference(Border.BorderBrushProperty, "Hairline");
        Rows.Children.Add(row);
        if (_into is null) _shown.Add(row);
        return row;
    }

    private static void SliderGrip(Slider slider)
    {
        var scale = new ScaleTransform();
        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, e) =>
        {
            if (e.OriginalSource is not Thumb thumb || thumb.Template.FindName("Knob", thumb) is not UIElement knob) return;
            knob.RenderTransform = scale;
            Motion.Press(scale, 1.24, 1.14);
        }), true);
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => Motion.Release(scale)), true);
    }

    private void AccentRow(string current)
    {
        string[] names = ["Hijau", "Biru", "Jingga", "Merah muda", "Ungu"];
        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (color, name) in AppSettings.AccentChoices.Zip(names))
        {
            var button = new RadioButton
            {
                IsChecked = current == color, Style = (Style)FindResource("AccentChoice"),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
                Margin = new(6, 0, 0, 0), ToolTip = T(name),
            };
            AutomationProperties.SetName(button, T(name));
            button.Checked += (_, _) => _settings.Update(s => s.Accent = color);
            choices.Children.Add(button);
        }
        Row("Warna aksen", choices, choices);
    }
}
