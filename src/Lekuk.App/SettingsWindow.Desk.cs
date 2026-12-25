using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Desk;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildWallpaper()
    {
        var s = _settings.Current;
        Header("Wallpaper");
        const int width = 560, height = 350;
        var picture = new ImageBrush { Stretch = Stretch.UniformToFill };
        var stage = new Border { Width = width * 0.75, Height = height * 0.75, CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 10), Background = picture }.Drawn();
        var missing = new TextBlock { Text = "", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.72, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, TextAlignment = TextAlignment.Center };
        var frame = new Grid { Width = stage.Width, HorizontalAlignment = HorizontalAlignment.Left };
        frame.Children.Add(new Border { CornerRadius = new CornerRadius(12), Margin = stage.Margin, Background = (Brush)FindResource("FieldFill") });
        frame.Children.Add(missing);
        frame.Children.Add(stage);
        AutomationProperties.SetName(stage, T("Pratinjau wallpaper"));
        Rows.Children.Add(new Viewbox { Child = frame, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });

        var apply = new Button { Content = T("Pasang di desktop"), Style = (Style)FindResource("PrimaryAction") };
        var restore = new Button { Content = T("Pulihkan wallpaper asli"), Margin = new Thickness(8, 0, 0, 0) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        actions.Children.Add(apply);
        actions.Children.Add(restore);
        Rows.Children.Add(actions);
        restore.IsEnabled = _app.Wallpaper.CanRestore;
        apply.Click += async (_, _) =>
        {
            apply.IsEnabled = restore.IsEnabled = false;
            string? problem = await _app.Wallpaper.ApplyAsync();
            apply.IsEnabled = true;
            restore.IsEnabled = _app.Wallpaper.CanRestore;
            Say(problem ?? T("Wallpaper dipasang. Yang asli tersimpan dan bisa dipulihkan kapan saja."));
        };
        restore.Click += async (_, _) =>
        {
            apply.IsEnabled = restore.IsEnabled = false;
            bool ok = await _app.Wallpaper.RestoreAsync();
            apply.IsEnabled = picture.ImageSource is not null;
            restore.IsEnabled = _app.Wallpaper.CanRestore;
            Say(!ok ? T("Wallpaper asli tidak bisa dipasang kembali.") : _app.Wallpaper.WasManaged ? T("Gambar aslinya kembali. Slideshow atau Spotlight perlu dinyalakan lagi di Pengaturan Windows.") : T("Wallpaper asli sudah kembali."));
        };

        FrameworkElement? palette = null, tile = null, source = null, whole = null;
        Choice("Jenis", [("Gradasi", WallpaperKind.Gradient), ("Abstrak", WallpaperKind.Abstract), ("Foto", WallpaperKind.Photo), ("Pola dari gambar", WallpaperKind.Pattern)], s.WallpaperKind, (x, v) => x.WallpaperKind = v);
        palette = PaletteRow();
        source = ImageRow();
        var fit = new ComboBox { Width = 222, ItemsSource = new[] { T("Penuhi layar"), T("Utuh, sisanya buram") }, SelectedIndex = s.WallpaperWhole ? 1 : 0 };
        fit.SelectionChanged += (_, _) => _settings.Update(x => x.WallpaperWhole = fit.SelectedIndex == 1);
        whole = Row("Penempatan foto", fit, fit);
        tile = Range("Ukuran pola", 80, 800, 40, " px", s.WallpaperTile, (x, v) => x.WallpaperTile = v, 60);
        Range("Butiran", 0, 100, 5, "%", s.WallpaperGrain, (x, v) => x.WallpaperGrain = v);
        Choice("Ganti otomatis", [("Tidak", WallpaperRotation.Off), ("Tiap jam", WallpaperRotation.Hourly), ("Tiap hari", WallpaperRotation.Daily)], s.WallpaperRotation, (x, v) => x.WallpaperRotation = v);
        Toggle("Pasang di semua layar", s.WallpaperAllScreens, (x, v) => x.WallpaperAllScreens = v);
        Note("Penggantian otomatis berhenti sendiri bila Anda memilih wallpaper lain di Pengaturan Windows.");

        // Geseran penggeser datang beruntun; cukup gambar yang terakhir.
        int version = 0;
        Action changed = Refresh;
        stage.Loaded += (_, _) => { _settings.Changed += changed; Refresh(); };
        stage.Unloaded += (_, _) => _settings.Changed -= changed;

        async void Refresh()
        {
            var now = _settings.Current;
            bool painted = now.WallpaperKind is WallpaperKind.Gradient or WallpaperKind.Abstract;
            if (palette is not null) palette.Visibility = now.WallpaperKind == WallpaperKind.Photo ? Visibility.Collapsed : Visibility.Visible;
            if (source is not null) source.Visibility = painted ? Visibility.Collapsed : Visibility.Visible;
            if (tile is not null) tile.Visibility = now.WallpaperKind == WallpaperKind.Pattern ? Visibility.Visible : Visibility.Collapsed;
            if (whole is not null) whole.Visibility = now.WallpaperKind == WallpaperKind.Photo ? Visibility.Visible : Visibility.Collapsed;
            int mine = ++version;
            await Task.Delay(60);
            if (mine != version) return;
            var image = await _app.Wallpaper.PreviewAsync(width, height);
            if (mine != version) return;
            picture.ImageSource = image;
            missing.Text = image is null ? now.WallpaperImage.Length == 0 ? T("Pilih gambarnya dulu di bawah.") : T("Gambarnya tidak bisa dibuka. Pilih gambar lain.") : "";
            apply.IsEnabled = image is not null && !_app.Wallpaper.IsBusy;
        }
    }

    private FrameworkElement PaletteRow()
    {
        var panel = new WrapPanel { MaxWidth = 366 };
        for (int i = -1; i < WallpaperPalette.All.Length; i++)
        {
            int index = i;
            var chip = new RadioButton { GroupName = "palet", IsChecked = _settings.Current.WallpaperPalette == i, Style = null, Margin = new Thickness(0, 0, 8, 8), ToolTip = i < 0 ? T("Acak") : T(WallpaperPalette.All[i].Name), Cursor = System.Windows.Input.Cursors.Hand };
            chip.Template = SwatchTemplate(i < 0 ? [.. WallpaperPalette.All.Take(9).Where((_, n) => n % 2 == 0).Select(p => p.Colors[2])] : WallpaperPalette.All[i].Colors);
            AutomationProperties.SetName(chip, (string)chip.ToolTip);
            chip.Checked += (_, _) => { _settings.Update(x => x.WallpaperPalette = index); };
            panel.Children.Add(chip);
        }
        var next = new Button { Content = T("Variasi lain"), Margin = new Thickness(0, 2, 0, 0) };
        next.Click += (_, _) => _settings.Update(x => x.WallpaperSeed = Random.Shared.Next(1, 1_000_000));
        var all = new StackPanel();
        all.Children.Add(panel);
        all.Children.Add(next);
        next.HorizontalAlignment = HorizontalAlignment.Left;
        var row = Row("Warna", all, all);
        row.Margin = new Thickness(0, 8, 0, 8);
        return row;
    }

    internal static ControlTemplate SwatchTemplate(string[] colors)
    {
        var ring = new FrameworkElementFactory(typeof(Border), "Ring");
        ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        ring.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        ring.SetValue(Border.PaddingProperty, new Thickness(2));
        var fill = new FrameworkElementFactory(typeof(Rectangle));
        fill.SetValue(WidthProperty, 34.0);
        fill.SetValue(HeightProperty, 26.0);
        fill.SetValue(Rectangle.RadiusXProperty, 7.0);
        fill.SetValue(Rectangle.RadiusYProperty, 7.0);
        // Warna gelap tetap terlihat batasnya di jendela gelap, begitu juga sebaliknya.
        fill.SetValue(Shape.StrokeProperty, new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0x80, 0x80)));
        fill.SetValue(Shape.FillProperty, new LinearGradientBrush([.. colors.Select((c, i) => new GradientStop((Color)ColorConverter.ConvertFromString(c), i / (colors.Length - 1.0)))], 35));
        ring.AppendChild(fill);
        var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = ring };
        foreach (var (property, brush) in new[] { (IsMouseOverProperty, "ControlStrongStrokeColorDefaultBrush"), (IsKeyboardFocusedProperty, "TextFillColorPrimaryBrush"), (System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, "AccentFillColorDefaultBrush") })
        {
            var trigger = new Trigger { Property = property, Value = true };
            trigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension(brush), "Ring"));
            template.Triggers.Add(trigger);
        }
        return template;
    }

    private FrameworkElement ImageRow()
    {
        string current = _settings.Current.WallpaperImage;
        var name = new TextBlock { Text = Describe(current), MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Opacity = 0.72, ToolTip = current };
        var file = new Button { Content = T("Pilih gambar") };
        var folder = new Button { Content = T("Pilih folder"), Margin = new Thickness(8, 0, 0, 0), ToolTip = T("Foto di folder ini bergantian bila penggantian otomatis dinyalakan") };
        file.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = T("Pilih gambar"), Filter = T("Gambar") + "|" + string.Join(';', WallpaperService.Types.Select(t => "*" + t)) };
            if (dialog.ShowDialog(this) == true) Set(dialog.FileName);
        };
        folder.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = T("Folder foto") };
            if (dialog.ShowDialog(this) == true) Set(dialog.FolderName);
        };
        var panel = new WrapPanel();
        panel.Children.Add(name);
        panel.Children.Add(file);
        panel.Children.Add(folder);
        return Row("Gambar", panel, panel);

        void Set(string path) { (name.Text, name.ToolTip) = (Describe(path), path); _settings.Update(x => x.WallpaperImage = path); }
        static string Describe(string path) => path.Length == 0 ? T("Belum dipilih") : System.IO.Path.GetFileName(path);
    }

    private void BuildStandby()
    {
        var s = _settings.Current;
        Header("Layar siaga");
        Choice("Muncul setelah komputer didiamkan", [.. StandbyRule.Minutes.Select(m => (m == 0 ? "Mati" : T("{0} menit", m), m))], s.StandbyMinutes, (x, v) => x.StandbyMinutes = v);
        Note("Jam besar satu layar penuh. Tidak muncul saat ada video, presentasi, permainan layar penuh, atau prompter yang berjalan.");
        Toggle("Cuaca", s.StandbyWeather, (x, v) => x.StandbyWeather = v);
        Toggle("Waktu ibadah", s.StandbyPrayer, (x, v) => x.StandbyPrayer = v);
        Toggle("Lagu yang diputar", s.StandbyMusic, (x, v) => x.StandbyMusic = v);
        Action("Gerakkan mouse untuk menutupnya", "Tampilkan sekarang", () => _app.ShowStandby());
        Note("Layar tetap mati menurut pengaturan daya Windows. Dari pukul 22 sampai 5, tampilannya diredupkan.");
    }

    private void BuildTools()
    {
        var s = _settings.Current;
        Header("Prompter");
        Action("Pilih naskah dan mulai di halaman Prompter", "Buka prompter", () => _app.OpenPage(NotchPage.Prompter));
        Range("Kecepatan", 40, 300, 10, T(" kata/mnt"), s.PrompterSpeed, (x, v) => x.PrompterSpeed = v, 96);
        Range("Ukuran huruf", 18, 48, 2, " px", s.PrompterFont, (x, v) => x.PrompterFont = v);
        Toggle("Hitung mundur 3 detik sebelum mulai", s.PrompterCountdown, (x, v) => x.PrompterCountdown = v);
        Entry("Judul saat naskah kosong", T("Prompter"), s.PrompterTitle, (x, v) => x.PrompterTitle = v, _ => true);
        Entry("Petunjuk saat naskah kosong", T("Kosongkan untuk memakai bawaan"), s.PrompterHint, (x, v) => x.PrompterHint = v, _ => true);
        Note("Selama naskah berjalan, peringatan hanya dicatat dan tidak dimunculkan. Mulai dan jeda bisa diberi pintasan di bagian Pintasan keyboard.");

        Header("Pratinjau berkas");
        Toggle("Tekan Spasi di File Explorer atau desktop", s.SpacePreview, (x, v) => x.SpacePreview = v);
        Note("Tekan Spasi pada berkas yang dipilih untuk melihat isinya, dan tekan lagi untuk menutup. Panah berpindah ke berkas lain.");

        Header("Kamera warna");
        Toggle("Ucapkan nama warna otomatis", s.ColorVoice, (x, v) => x.ColorVoice = v);
        if (!Lekuk.Windows.Speech.Has(Culture.TwoLetterISOLanguageName)) Note("Suara untuk bahasa ini belum terpasang di Windows, jadi dipakai suara bahasa lain. Tambahkan di Pengaturan Windows, bagian Ucapan.");
    }
}
