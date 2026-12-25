using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Lekuk.App.Widgets;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Widgets;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildWidgets()
    {
        var s = _settings.Current;
        Header("Widget");
        var on = new SettingsSwitch { IsChecked = s.WidgetsOn, MinWidth = 0 };
        on.WhenToggled(v => { WidgetHost.Enable(_app, v); Dispatcher.BeginInvoke(Build); });
        Row("Tampilkan widget di desktop", on, on);
        Note("Geser untuk memindahkan, klik untuk membuka halamannya, klik kanan untuk ukuran dan warna.");
        Range("Kepekatan latar", 0, 100, 5, "%", s.WidgetOpacity, (x, v) => x.WidgetOpacity = v);
        Toggle("Selalu di atas jendela lain", s.WidgetsOnTop, (x, v) => x.WidgetsOnTop = v);
        Toggle("Kunci posisi", s.WidgetsLocked, (x, v) => x.WidgetsLocked = v);
        Toggle("Rapikan ke grid setelah digeser", s.WidgetsSnap, (x, v) => x.WidgetsSnap = v);
        Range("Jarak dari tepi layar", 0, 80, 4, " px", s.WidgetMargin, (x, v) => (x.Widgets, x.WidgetMargin) = (WidgetGrid.Shift(x.Widgets, x.WidgetMargin, v, WidgetHost.AreaOf), v));
        Action("Kembalikan semua widget ke kanan atas", "Susun ulang", () => WidgetHost.Arrange(_app));

        Header("Galeri");
        Note("Klik ukurannya untuk menambahkan widget itu ke desktop.");
        var gallery = new UniformGrid { Columns = 2, Margin = new Thickness(-6, 4, -6, 0) };
        gallery.SizeChanged += (_, _) => gallery.Columns = gallery.ActualWidth < 535 ? 1 : 2;
        Rows.Children.Add(gallery);
        Header("Di desktop sekarang");
        var list = new StackPanel();
        Rows.Children.Add(list);
        if (_into is not null) return;
        foreach (var kind in Enum.GetValues<WidgetKind>()) gallery.Children.Add(GalleryItem(kind, () => { on.IsChecked = true; ShowPlaced(list); }));
        ShowPlaced(list);
    }

    private FrameworkElement GalleryItem(WidgetKind kind, Action added)
    {
        string name = T(WidgetText.Name(kind));
        var size = WidgetGrid.Sizes(kind)[0];
        var (width, height) = WidgetGrid.Size(size);
        var card = new WidgetCard(_app) { Width = width, Height = height, IsHitTestVisible = false };
        card.Show(new("galeri", kind, size, 0, 0));
        // Latar menyerupai wallpaper, karena widget selalu dilihat di atasnya.
        var stage = new Border
        {
            Height = 152, CornerRadius = new CornerRadius(12), Padding = new Thickness(12),
            Background = new LinearGradientBrush(Color.FromRgb(0x6B, 0x84, 0xA3), Color.FromRgb(0x47, 0x5A, 0x78), 60),
            Child = new Viewbox { Child = card, StretchDirection = StretchDirection.DownOnly },
        };
        var buttons = new WrapPanel();
        foreach (var option in WidgetGrid.Sizes(kind))
        {
            var button = new Button { Content = T(WidgetText.Name(option)), FontSize = 12.5, Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(4, 0, 0, 0) };
            AutomationProperties.SetName(button, T("Tambah {0}, ukuran {1}", name, T(WidgetText.Name(option))));
            button.Click += (_, _) =>
            {
                bool ok = WidgetHost.Add(_app, kind, option);
                Say(ok ? T("{0} ditambahkan di desktop.", name) : T("Sudah {0} widget. Hapus salah satu dulu.", AppSettings.MaxWidgets));
                if (ok) added();
            };
            buttons.Children.Add(button);
        }
        var foot = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        foot.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 5) });
        foot.Children.Add(buttons);
        var item = new StackPanel { Margin = new Thickness(6, 0, 6, 18) };
        item.Children.Add(stage);
        item.Children.Add(foot);
        return item;
    }

    private void ShowPlaced(StackPanel list)
    {
        list.Children.Clear();
        var widgets = _settings.Current.Widgets;
        if (widgets.Length == 0) list.Children.Add(new TextBlock { Text = T("Belum ada widget."), Opacity = 0.72 });
        foreach (var widget in widgets)
        {
            string name = T(WidgetText.Name(widget.Kind));
            if (widget.Kind == WidgetKind.Note && _app.Notes.Book.Find(widget.Note) is { Title.Length: > 0 } note) name = $"{name}: {note.Title}";
            var remove = Move("\uE74D", "Hapus", true, () => { WidgetHost.Remove(_app, widget.Id); ShowPlaced(list); });
            AutomationProperties.SetName(remove, T("Hapus {0}", name));
            var row = new DockPanel { MinHeight = 40 };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(new TextBlock { Text = $"{name}  ·  {T(WidgetText.Name(widget.Size))}", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            list.Children.Add(row);
        }
    }
}
