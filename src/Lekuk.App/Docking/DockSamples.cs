using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Desk;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Contoh Dock untuk pemeriksa tampilan. Digambar di luar layar tanpa menyentuh taskbar dan jendela pengguna.</summary>
internal static class DockSamples
{
    private const int Width = 1920, Height = 1080;

    public static async Task RunAsync(AppServices app, Func<string, bool> wanted, Action<Window, string, Brush?> save)
    {
        if (Environment.GetEnvironmentVariable("LEKUK_FOTO") is { Length: > 0 } only && !only.Contains("dock")) return;
        var picture = Images.FromPixels(WallpaperPainter.Paint(WallpaperPlan.Recipe(WallpaperKind.Gradient, 2, 11, 0, ""), Width, Height), Width, Height);
        Glass.Sample = picture;
        using var host = new DockHost(app);
        // Aplikasi pribadi pengguna tidak ikut tergambar.
        InstalledApp[] apps = [.. (await app.Apps.GetAsync()).Where(a => a.Target.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) || a.Target.Contains("windows.", StringComparison.OrdinalIgnoreCase))];
        app.Apps.Use(apps);
        // Hanya aplikasi bawaan Windows, supaya gambar periksa tidak memuat aplikasi pribadi.
        string[] ids = ["Microsoft.Windows.Explorer", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Microsoft.Paint_8wekyb3d8bbwe!App", "Microsoft.Windows.Photos_8wekyb3d8bbwe!App", "Microsoft.WindowsStore_8wekyb3d8bbwe!App", "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App", "Microsoft.ScreenSketch_8wekyb3d8bbwe!App"];
        var known = ids.Select(id => apps.FirstOrDefault(a => a.Target.EndsWith(@"\" + id, StringComparison.OrdinalIgnoreCase))).OfType<InstalledApp>().Select(a => new KnownApp(a.Name, a.Target, a.Path)).ToArray();
        DockItem Pin(int i) => DockActions.PinOf(known[i % known.Length]);
        var group = new DockItem(DockKind.Group, "Alat") { Items = [Pin(2), Pin(3), Pin(7), Pin(8)] };
        app.Settings.Update(s => (s.DockSeeded, s.DockItems) = (true, [new(DockKind.Start), new(DockKind.Search), Pin(0), Pin(1), Pin(4), Pin(5), group, new(DockKind.Separator), new(DockKind.Player), new(DockKind.Notes), new(DockKind.Control), new(DockKind.Desktop), new(DockKind.Downloads), new(DockKind.Trash)]));
        AppWindow Fake(int handle, string title, bool small = false) => new(handle, "", "", title, small, "contoh");
        host.Running.Show(new(known), [new(known[0], [Fake(1, "Dokumen"), Fake(2, "Gambar liburan"), Fake(3, "Unduhan", true)]), new(known[1], [Fake(4, "catatan rapat.txt - Notepad")]), new(known[6], [Fake(5, "Pengaturan")])], 1);

        await Shot("dock-kaca", _ => { });
        await Shot("dock-kaca-besar", _ => { }, 700);
        await Shot("dock-kaca-tanpa-batas", s => (s.DockBorder, s.DockOpacity, s.DockBlur) = (false, 20, 30));
        await Shot("dock-nama", s => (s.DockLabels, s.DockSize, s.DockSpacing) = (true, 48, 18));
        await Shot("dock-polos", s => (s.DockMaterial, s.DockOpacity, s.DockCorner, s.DockSize) = (DockMaterial.Flat, 90, 10, 36));
        await Shot("dock-kiri-besar", s => (s.DockPlace, s.DockSize, s.DockMagnify) = (DockPlace.Left, 56, 170), 260);
        await Shot("dock-taskbar", s => (s.DockLayout, s.DockSize, s.DockPlace) = (DockLayout.Taskbar, 36, DockPlace.Center));

        if (wanted("dock-periksa")) System.IO.File.WriteAllLines(System.IO.Path.Combine(app.Folder, "dock-periksa.txt"), await CheckAsync());
        await Bar("dock-bar-kaca", _ => { });
        await Bar("dock-bar-lengkap", s => (s.BarLeft, s.BarRight, s.BarSeconds, s.StartLogo) = ([BarItem.Logo, BarItem.AppName, BarItem.Weather, BarItem.Cpu, BarItem.Ram, BarItem.Network], [BarItem.Tray, .. BarRules.DefaultRight, BarItem.Notifications, BarItem.Assistant], true, StartLogo.Windows));
        await Bar("dock-bar-polos", s => (s.BarMaterial, s.BarOpacity, s.BarColor, s.StartLogo, s.BarDate) = (DockMaterial.Flat, 100, "#FAFAFC", StartLogo.Grid, false));
        await Bar("dock-bar-aksen", s => (s.BarOpacity, s.BarColor, s.BarHeight) = (90, "aksen", 40));

        app.Settings.Update(s => (s.StartSeeded, s.StartPins) = (true, [.. known.Select(DockActions.PinOf), .. known.Take(4).Select(DockActions.PinOf)]));
        await Start("dock-mulai", _ => { });
        await Start("dock-mulai-kecil", s => s.StartSize = StartSize.Small);
        await Start("dock-mulai-cari", _ => { }, "kal");
        await Start("dock-mulai-laci", s => s.StartStyle = StartStyle.Drawer);

        if (wanted("dock-stage"))
        {
            using var stages = new StageHost(app, host);
            BitmapSource Shade(int seed) => Images.FromPixels(WallpaperPainter.Paint(WallpaperPlan.Recipe(WallpaperKind.Abstract, seed, seed, 0, ""), 480, 300), 480, 300);
            stages.Show([known[1].Target, known[6].Target], [(4, Shade(4)), (5, Shade(7))]);
            host.Running.Show(new(known), [.. host.Running.Apps, new(known[2], [Fake(6, "Kalkulator"), Fake(7, "Kalkulator")]), new(known[3], [Fake(8, "Gambar tanpa judul - Paint")])], 1);
            stages.Show([known[1].Target, known[6].Target, known[2].Target, known[3].Target], [(6, Shade(3)), (7, Shade(5))]);
            foreach (var side in new[] { StageSide.Left, StageSide.Right })
            {
                app.Settings.Update(s => s.StageSide = side);
                var stage = new StageWindow(app, host, stages, new(0, 0, Width, Height, "contoh")) { Fixed = (-20000, 0) };
                stage.Open();
                await Task.Delay(700);
                save(stage, "dock-stage-" + side, new ImageBrush(picture) { Viewbox = new Rect(0, 0.2, 0.12, 0.6), Stretch = Stretch.Fill });
                stage.Close();
            }
        }

        if (wanted("dock-menu"))
        {
            var window = Open();
            await Task.Delay(400);
            var cards = new List<Border>();
            Flyout.Passive = menu => cards.Add(menu.Detach());
            host.Menus.Open(window, window.Tiles.First(t => t.Pin?.Target == known[0].Target));
            host.Menus.Open(window, window.Tiles.First(t => t.Pin is null));
            host.Menus.Open(window, window.Tiles.First(t => t.Kind == DockKind.Trash));
            host.Menus.OpenGroup(window, window.Tiles.First(t => t.Kind == DockKind.Group));
            Flyout.Passive = null;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var card in cards) { card.VerticalAlignment = VerticalAlignment.Bottom; row.Children.Add(card); }
            var sheet = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -9000, Top = 0, SizeToContent = SizeToContent.WidthAndHeight, Content = row, Background = Brushes.Transparent };
            sheet.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Lekuk;component/Ui/Implicit.xaml", UriKind.Relative) });
            sheet.Show();
            await Task.Delay(700);
            save(sheet, "dock-menu", null);
            sheet.Close();
            window.Close();
        }
        Glass.Sample = null;

        // Geseran dan klik dijalankan tanpa mouse, langsung pada penangannya.
        async Task<List<string>> CheckAsync()
        {
            var lines = new List<string>();
            var keep = app.Settings.Current.DockItems;
            var window = Open();
            await Task.Delay(300);
            string Order() => string.Join(' ', app.Settings.Current.DockItems.Select(i => i.Kind == DockKind.App ? i.Name.Split(' ')[^1] : i.Kind == DockKind.Group ? $"[{i.Items.Length}]" : i.Kind.ToString()[..2]));
            void Check(string name, bool ok, string detail = "") => lines.Add($"{(ok ? "OK   " : "GAGAL")} {name} {detail}");
            DockTile Tile(Func<DockTile, bool> which) => window.Tiles.First(which);
            Point Middle(DockTile tile) { var r = window.RestOf(tile); return new(r.X + r.Width / 2, window.ActualHeight - 34); }
            async Task Drag(DockTile tile, Point to)
            {
                var from = Middle(tile);
                window.PointerDown(tile, from);
                for (int i = 1; i <= 8; i++) { window.PointerMove(from + (to - from) * (i / 8.0), true); await Task.Delay(16); }
                await Task.Delay(120);
                window.PointerUp(null, System.Windows.Input.ModifierKeys.None);
                await Task.Delay(250);
            }
            string before = Order();
            var second = Tile(t => t.Pin?.Target == known[1].Target);
            await Drag(second, Middle(Tile(t => t.Pin?.Target == known[4].Target)) + new Vector(12, 0));
            int a = Array.FindIndex(app.Settings.Current.DockItems, i => i.Target == known[1].Target), b = Array.FindIndex(app.Settings.Current.DockItems, i => i.Target == known[4].Target);
            Check("geser ke kanan mengubah urutan", a == b + 1, $"{before} -> {Order()}");
            await Drag(Tile(t => t.Pin?.Target == known[1].Target), Middle(Tile(t => t.Kind == DockKind.Group)));
            Check("dijatuhkan di grup masuk ke grup", app.Settings.Current.DockItems.First(i => i.Kind == DockKind.Group).Items.Length == 5 && app.Settings.Current.DockItems.All(i => i.Target != known[1].Target), Order());
            await Drag(Tile(t => t.Pin?.Target == known[4].Target), new Point(400, 6));
            Check("digeser keluar dilepas dari Dock", app.Settings.Current.DockItems.All(i => i.Target != known[4].Target), Order());
            var loose = Tile(t => t.Pin is null);
            string target = loose.Running!.App.Target;
            await Drag(loose, Middle(Tile(t => t.Pin?.Target == known[0].Target)) - new Vector(12, 0));
            Check("aplikasi berjalan digeser menjadi tersemat", Array.FindIndex(app.Settings.Current.DockItems, i => i.Target == target) is var at and > 0 && app.Settings.Current.DockItems[at + 1].Target == known[0].Target, Order());
            // Ikon di bawah mouse tidak boleh berganti selama Dock membesar.
            var aim = Tile(t => t.Kind == DockKind.Notes);
            var spot = Middle(aim);
            var seen = new HashSet<DockTile?>();
            window.PointerMove(spot, false);
            for (int i = 0; i < 20; i++) { await Task.Delay(16); seen.Add(window.InputHitTest(spot) is DependencyObject d ? Up(d) : null); }
            Check("ikon di bawah mouse tetap sama saat membesar", seen.Count == 1 && seen.First() == aim, $"{seen.Count} ikon");
            window.Close();
            app.Settings.Update(s => s.DockItems = keep);
            return lines;

            static DockTile? Up(DependencyObject d) { while (d is not null and not DockTile) d = VisualTreeHelper.GetParent(d); return d as DockTile; }
        }

        async Task Start(string name, Action<AppSettings> change, string? search = null)
        {
            if (!wanted(name)) return;
            app.Settings.Update(change);
            var window = new StartWindow(app, host) { Passive = true, ShowActivated = false, Left = -20000, Top = 0 };
            await window.OpenAsync(null);
            if (search is not null) { await app.Search.PrepareAsync(); window.Search(search); }
            await Task.Delay(1500);
            save(window, name, new ImageBrush(picture));
            window.Close();
            app.Settings.Update(s => (s.StartSize, s.StartStyle) = (StartSize.Medium, StartStyle.Classic));
        }

        async Task Bar(string name, Action<AppSettings> change)
        {
            if (!wanted(name)) return;
            app.Settings.Update(change);
            var window = new BarWindow(app, host, new(0, 0, Width, Height, "contoh")) { Fixed = (-20000, 0) };
            window.Open();
            await Task.Delay(700);
            double part = window.ActualHeight / (Height / VisualTreeHelper.GetDpi(window).DpiScaleY);
            save(window, name, new ImageBrush(picture) { Viewbox = new Rect(0, 0, 1, part), Stretch = Stretch.Fill });
            window.Close();
            var usual = new AppSettings();
            app.Settings.Update(s => (s.BarLeft, s.BarRight, s.BarSeconds, s.StartLogo, s.BarMaterial, s.BarOpacity, s.BarColor, s.BarDate, s.BarHeight) = (usual.BarLeft, usual.BarRight, usual.BarSeconds, usual.StartLogo, usual.BarMaterial, usual.BarOpacity, usual.BarColor, usual.BarDate, usual.BarHeight));
        }

        DockWindow Open()
        {
            var window = new DockWindow(app, host, new(0, 0, Width, Height, "contoh")) { Fixed = (-20000, 0) };
            window.Open();
            return window;
        }

        async Task Shot(string name, Action<AppSettings> change, double? mouse = null)
        {
            if (!wanted(name)) return;
            app.Settings.Update(change);
            var window = Open();
            if (mouse is { } x) window.PointerMove(new(x, window.ActualHeight - 30), false);
            await Task.Delay(1100);
            double part = window.ActualHeight / (Height / VisualTreeHelper.GetDpi(window).DpiScaleY);
            save(window, name, new ImageBrush(picture) { Viewbox = new Rect(0, 1 - part, 1, part), Stretch = Stretch.Fill });
            window.Close();
            var before = new AppSettings();
            app.Settings.Update(s => (s.DockBorder, s.DockOpacity, s.DockBlur, s.DockLabels, s.DockSize, s.DockSpacing, s.DockMaterial, s.DockCorner, s.DockPlace, s.DockMagnify, s.DockLayout) =
                (before.DockBorder, before.DockOpacity, before.DockBlur, before.DockLabels, before.DockSize, before.DockSpacing, before.DockMaterial, before.DockCorner, before.DockPlace, before.DockMagnify, before.DockLayout));
        }
    }
}
