using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Lekuk.Core;

namespace Lekuk.App.Ui;

/// <summary>Potongan tampilan kecil yang dibuat dari kode, memakai gaya yang sama dengan Kit.xaml.</summary>
public static class Make
{
    public static TextBlock Text(string text, string? style = "Dim", double size = 0)
    {
        var block = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        if (style is not null) block.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (size > 0) block.FontSize = size;
        return block;
    }

    public static TextBlock Glyph(string icon, double size = 15) => Text(icon, "Icon", size);

    public static Button IconButton(string icon, string label, Action click, bool small = false)
    {
        var button = new Button { Content = icon, ToolTip = label };
        button.SetResourceReference(FrameworkElement.StyleProperty, "IconButton");
        if (small) (button.Width, button.Height, button.FontSize) = (26, 26, 11);
        AutomationProperties.SetName(button, label);
        button.Click += (_, e) => { e.Handled = true; click(); };
        return button;
    }

    /// <summary>Tombol salin yang berubah menjadi centang sesaat setelah berhasil.</summary>
    public static Button CopyButton(Func<bool> copy)
    {
        Button button = null!;
        button = IconButton("\uE8C8", T("Salin"), async () =>
        {
            if (!copy()) return;
            (button.Content, button.ToolTip) = ("\uE73E", T("Disalin"));
            await Task.Delay(1600);
            (button.Content, button.ToolTip) = ("\uE8C8", T("Salin"));
        }, true);
        return button;
    }

    public static Button Button(string label, Action click, bool primary = false)
    {
        var button = new Button { Content = label };
        button.SetResourceReference(FrameworkElement.StyleProperty, primary ? "PrimaryButton" : "SoftButton");
        button.Click += (_, e) => { e.Handled = true; click(); };
        return button;
    }

    public static RadioButton Chip(string label, bool isChecked, Action click)
    {
        var chip = new RadioButton { Content = label, IsChecked = isChecked, Padding = new Thickness(10, 5, 10, 5) };
        chip.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
        chip.Checked += (_, _) => click(); // juga untuk pemilihan lewat keyboard dan pembaca layar
        return chip;
    }

    /// <summary>Baris daftar: isi utama mengisi ruang, sisanya menempel di kanan. Tanpa aksi klik, hanya tampilan.</summary>
    public static FrameworkElement Row(FrameworkElement main, Action? click, params FrameworkElement[] side)
    {
        var panel = new DockPanel { MinHeight = 38 };
        foreach (var element in side.Reverse())
        {
            DockPanel.SetDock(element, Dock.Right);
            panel.Children.Add(element);
        }
        panel.Children.Add(main);
        if (click is not null) return Clickable(panel, click, "RowButton");
        var row = new Border { Child = panel };
        row.SetResourceReference(FrameworkElement.StyleProperty, "Row");
        return row;
    }

    /// <summary>Isi bebas yang bertingkah sebagai tombol, termasuk untuk keyboard dan pembaca layar.</summary>
    public static Button Clickable(FrameworkElement content, Action click, string style = "NotchButton")
    {
        var button = new Button { Content = content };
        button.SetResourceReference(FrameworkElement.StyleProperty, style);
        button.Click += (_, e) => { e.Handled = true; click(); };
        return button;
    }

    /// <summary>Tombol pintasan dengan ikon asli aplikasi atau berkasnya.</summary>
    /// <param name="mini">Ikonnya saja, dalam ukuran kecil.</param>
    public static Button Shortcut(ShortcutItem item, bool mini = false)
    {
        string name = T(item.Name);
        double side = mini ? 18 : 26;
        FrameworkElement icon;
        if (item.Glyph is { } glyph) icon = Glyph(glyph, mini ? 15 : 21);
        else
        {
            var image = new Image { Width = side, Height = side };
            LoadIcon(image, item.Target, 64);
            icon = image;
        }
        icon.Height = side;
        if (mini)
        {
            var small = Clickable(icon, () => Shell.Open(item.Target));
            (small.Width, small.Height, small.Padding, small.ToolTip, small.VerticalAlignment) = (36, 34, new Thickness(0), name, VerticalAlignment.Center);
            AutomationProperties.SetName(small, name);
            return small;
        }
        var label = new TextBlock { Text = name, FontSize = 12, Margin = new Thickness(4, 6, 4, 0), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var content = new StackPanel();
        content.Children.Add(icon);
        content.Children.Add(label);
        var button = Clickable(content, () => Shell.Open(item.Target));
        (button.Width, button.Height, button.Padding) = (78, 68, new Thickness(0));
        if (item.Glyph is null) button.ToolTip = item.Target.Replace(Windows.InstalledApps.Folder, "");
        AutomationProperties.SetName(button, name);
        return button;
    }

    public static async void LoadIcon(Image image, string path, int size) => image.Source = await IconLoader.GetAsync(path, size) ?? image.Source;

    /// <summary>Jam besar; AM/PM ditulis kecil di belakangnya supaya angkanya tetap menonjol.</summary>
    public static void SetClock(this TextBlock block, DateTime time)
    {
        string clock = L.BigClock(time), half = L.HalfDay(time), all = clock + half;
        if (block.Tag as string == all) return;
        block.Tag = all;
        block.Inlines.Clear();
        block.Inlines.Add(new Run(clock));
        if (half.Length > 0) block.Inlines.Add(new Run(" " + half) { FontSize = Math.Max(10, block.FontSize * 0.36) });
    }

    /// <summary>Dipanggil saat pengguna mengubah centang. Pembaca layar mengubahnya tanpa memicu Click, jadi Click saja tidak cukup.</summary>
    public static void WhenToggled(this ToggleButton box, Action<bool> changed)
    {
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        box.Click += (_, e) => e.Handled = true; // barisnya juga tombol dan tidak boleh ikut terklik
    }

    public static void Show(this UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    public static void Tint(this TextBlock text, string resource) => text.SetResourceReference(TextBlock.ForegroundProperty, resource);

    public static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
