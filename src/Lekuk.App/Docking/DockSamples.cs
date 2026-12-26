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

    // Beban tetap agar alokasi selama animasi bisa dibandingkan antarrevisi.
    internal static async Task<object> MeasureAsync(AppServices app)
    {
        app.Settings.Update(s =>
        {
            s.DockOn = s.StageOn = s.DockHideTaskbar = false;
            s.DockSeeded = s.DockRunning = true;
            s.DockItems = [new(DockKind.Start), new(DockKind.Search), new(DockKind.Notes), new(DockKind.Control)];
            s.DockMaterial = DockMaterial.Flat;
            s.DockIconFolder = "";
        });
        using var host = new DockHost(app);
        using var stages = new StageHost(app, host);
        var screen = new MonitorBounds(0, 0, Width, Height, "contoh");
        var dock = new DockWindow(app, host, screen) { Fixed = (-20000, 0) };
        var stage = new StageWindow(app, host, stages, screen) { Fixed = (-20000, 0) };
        var apps = Enumerable.Range(0, 12).Select(i =>
            new RunningApp(new KnownApp($"Contoh {i}", Environment.ProcessPath!),
                [.. Enumerable.Range(i * 3 + 1, 3).Select(j => new AppWindow(j, "", "", $"Jendela {j}", false, screen.Device))])).ToList();
        var match = new AppMatch(apps.Select(x => x.App));
        host.Running.Show(match, apps, 1);
        for (int i = 1; i <= 36; i++) host.Pictures.Put(i, Images.FromPixels(new byte[480 * 270 * 4], 480, 270));
        dock.Open();
        stage.Open();
        await Task.Delay(700);
        var clock = new System.Diagnostics.Stopwatch();
        for (int i = 0; i < 40; i++) dock.SampleFrame(i * 22);
        long start = GC.GetAllocatedBytesForCurrentThread();
        clock.Start();
        const int frames = 1200;
        for (int i = 0; i < frames; i++) dock.SampleFrame(300 + i % 120 * 8);
        clock.Stop();
        long dockBytes = (GC.GetAllocatedBytesForCurrentThread() - start) / frames;
        start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 2; i <= 25; i++)
        {
            host.Running.Show(match, apps, i);
            stage.Refresh();
        }
        long stageBytes = (GC.GetAllocatedBytesForCurrentThread() - start) / 24;
        await Task.Delay(700);
        var process = System.Diagnostics.Process.GetCurrentProcess();
        var result = new
        {
            dockBytesPerFrame = dockBytes, dockUsPerFrame = Math.Round(clock.Elapsed.TotalMicroseconds / frames, 1),
            stageBytesPerSwitch = stageBytes, previews = Enumerable.Range(1, 36).Count(i => host.Pictures.Of(i) is not null),
            privateMiB = process.PrivateMemorySize64 / 1048576, workingSetMiB = process.WorkingSet64 / 1048576
        };
        stage.Close();
        dock.Close();
        return result;
    }

    private static IEnumerable<TPart> Down<TPart>(DependencyObject root) where TPart : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TPart part) yield return part;
            foreach (var deeper in Down<TPart>(child)) yield return deeper;
        }
    }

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
        await Shot("dock-sistem", s => (s.DockSystem, s.DockFade) = (DockSystem.Always, 60));
        await Shot("dock-sistem-kanan", s => (s.DockSystem, s.DockPlace, s.DockTray) = (DockSystem.Always, DockPlace.Right, false), 1500);
        var usual = app.Settings.Current.DockItems;
        DockItem[] many = [new(DockKind.Start), .. Enumerable.Range(0, 34).Select(i => Pin(i) with { Name = $"Aplikasi {i + 1}", Target = @"C:\contoh\" + i + ".exe" })];
        await Shot("dock-penuh", s => (s.DockItems, s.DockSize, s.DockLabels, s.DockSystem) = (many, 56, true, DockSystem.Always));
        await Shot("dock-penuh-taskbar", s => (s.DockItems, s.DockLayout, s.DockSize) = (many, DockLayout.Taskbar, 48));
        app.Settings.Update(s => s.DockItems = usual);

        if (wanted("dock-periksa")) System.IO.File.WriteAllLines(System.IO.Path.Combine(app.Folder, "dock-periksa.txt"), await CheckAsync());
        await Bar("dock-bar-kaca", _ => { });
        await Bar("dock-bar-lengkap", s => (s.BarLeft, s.BarRight, s.BarSeconds, s.StartLogo) = ([BarItem.Logo, BarItem.AppName, BarItem.Weather, BarItem.Cpu, BarItem.Temperature, BarItem.Gpu, BarItem.Fan, BarItem.Ram, BarItem.Network], [BarItem.Tray, .. BarRules.DefaultRight, BarItem.Notifications, BarItem.Assistant], true, StartLogo.Windows));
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
            stages.Show([(4, Shade(4)), (5, Shade(7))]);
            host.Running.Show(new(known), [.. host.Running.Apps, new(known[2], [Fake(6, "Kalkulator"), Fake(7, "Kalkulator")]), new(known[3], [Fake(8, "Gambar tanpa judul - Paint")])], 1);
            stages.Show([(6, Shade(3)), (7, Shade(5))]);
            foreach (var side in new[] { StageSide.Left, StageSide.Right })
            {
                app.Settings.Update(s => s.StageSide = side);
                var stage = new StageWindow(app, host, stages, new(0, 0, Width, Height, "contoh")) { Fixed = (-20000, 0) };
                stage.Open();
                await Task.Delay(700);
                save(stage, "dock-stage-" + side, new ImageBrush(picture) { Viewbox = new Rect(0, 0.2, 0.12, 0.6), Stretch = Stretch.Fill });
                System.Windows.Input.MouseEventArgs Enter() => new(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent };
                stage.At(4).Card.RaiseEvent(Enter());
                stage.At(4).Close.RaiseEvent(Enter());
                stage.At(1).Card.RaiseEvent(Enter());
                await Task.Delay(400);
                save(stage, "dock-stage-tutup-" + side, new ImageBrush(picture) { Viewbox = new Rect(0, 0.2, 0.12, 0.6), Stretch = Stretch.Fill });
                var order = stages.For("contoh").SelectMany(a => a.Windows).Select(w => (int)w.Handle);
                if (!order.SequenceEqual([1, 2, 3, 4, 6, 7, 8, 5])) throw new InvalidOperationException("Urutan Stage Manager tidak sesuai Dock.");
                var scroll = (ScrollViewer)((Border)((Grid)stage.Content).Children[0]).Child;
                var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120)
                { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
                scroll.RaiseEvent(wheel);
                await Task.Delay(320);
                if (scroll.VerticalOffset < 100) throw new InvalidOperationException("Roda mouse tidak menggeser daftar.");
                scroll.ScrollToEnd();
                await Task.Delay(120);
                if (scroll.VerticalOffset <= 0 || scroll.VerticalOffset < scroll.ScrollableHeight - 1) throw new InvalidOperationException("Jendela terakhir tidak terjangkau.");
                save(stage, "dock-stage-akhir-" + side, new ImageBrush(picture) { Stretch = Stretch.Fill });
                app.Settings.Update(s => s.StageAutoHide = true);
                stage.CheckSpace();
                await Task.Delay(400);
                save(stage, "dock-stage-sembunyi-" + side, new ImageBrush(picture) { Stretch = Stretch.Fill });
                bool away = stage.IsTucked;
                stage.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent });
                if (!away || stage.IsTucked) throw new InvalidOperationException("Stage Manager tidak sembunyi atau tidak muncul lagi.");
                app.Settings.Update(s => s.StageAutoHide = false);
                stage.Close();
            }

            // Kartu yang menutup tetap terlihat sebentar, dan urutan yang lain tidak terganggu, juga bila jendelanya berganti lagi di tengah gerakan.
            var moving = new StageWindow(app, host, stages, new(0, 0, Width, Height, "contoh")) { Fixed = (-20000, 0), Moves = true };
            moving.Open();
            await Task.Delay(300);
            var shown = host.Running.Apps.ToList();
            int whole = moving.Cards.Count();
            void Leave(params int[] gone)
            {
                host.Running.Show(new(known), [.. shown.Select(a => a with { Windows = [.. a.Windows.Where(w => !gone.Contains((int)w.Handle))] }).Where(a => a.Windows.Length > 0)], 1);
                moving.Refresh();
            }
            bool Tidy() => moving.Cards.SequenceEqual(stages.For("contoh").SelectMany(a => a.Windows).Select(w => (UIElement)moving.At(w.Handle).Card));
            Leave(2, 6);
            bool fading = moving.Cards.Count() == whole;
            await Task.Delay(80);
            Leave(6, 7);
            await Task.Delay(500);
            bool settled = Tidy() && moving.Cards.Count() == whole - 2;
            Leave();
            await Task.Delay(500);
            bool back = Tidy() && moving.Cards.Count() == whole && moving.Cards.All(c => c is FrameworkElement { ActualHeight: > 90 });
            moving.Close();
            if (System.Windows.SystemParameters.ClientAreaAnimation && !fading || !settled || !back) throw new InvalidOperationException($"Kartu Stage Manager tidak beres setelah bergerak: {fading} {settled} {back}.");

            // Tombol X menutup jendelanya saja, tanpa membukanya lebih dulu.
            bool closed = false, activated = false;
            var real = new Window { Title = "Uji tutup", Left = -20000, Top = 0, Width = 200, Height = 120, ShowActivated = false, ShowInTaskbar = false };
            real.Closed += (_, _) => closed = true;
            real.Activated += (_, _) => activated = true;
            real.Show();
            nint handle = new System.Windows.Interop.WindowInteropHelper(real).Handle;
            host.Running.Show(new(known), [new(known[1], [Fake((int)handle, "Uji tutup")])], 0);
            var single = new StageWindow(app, host, stages, new(0, 0, Width, Height, "contoh")) { Fixed = (-20000, 0) };
            single.Open();
            single.At(handle).Close.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Task.Delay(400);
            single.Close();
            if (!closed || activated) throw new InvalidOperationException("Tombol X tidak menutup jendelanya saja.");
            host.Running.Show(new(known), shown, 1); // contoh sesudahnya memakai jendela yang sama
        }

        if (wanted("dock-panel"))
        {
            foreach (var id in new[] { NotchPage.Calendar, NotchPage.Chat, NotchPage.Weather, NotchPage.Notifications, NotchPage.System })
            {
                var info = Pages.PageCatalog.Get(id);
                var shade = new ShadeWindow(app, T(info.Title), (_, focus) =>
                    id == NotchPage.Chat ? new Pages.ChatPage(app, focus) : info.Create(app))
                    { Passive = true, Left = -20000, Top = 0 };
                shade.Anchor(id is NotchPage.Weather or NotchPage.Notifications ? 30 : 1890);
                shade.Open(new(0, 0, Width, Height, "contoh"), 32);
                await Task.Delay(380);
                if (!shade.IsOpen || shade.ActualHeight < 95 || shade.Offset < -1) throw new InvalidOperationException("Panel bar tidak terbuka.");
                save(shade, "dock-panel-" + id, new ImageBrush(picture));
                shade.Dismiss(false);
                await Task.Delay(260);
                shade.Close();
            }
        }

        if (wanted("dock-suara"))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var sheet = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -9000, Top = 0, SizeToContent = SizeToContent.WidthAndHeight, Content = row };
            sheet.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
            var strip = new StatusStrip(app, host, sheet, false);
            strip.Build([BarItem.Volume, BarItem.Battery], 34);
            row.Children.Add(strip);
            sheet.Show();
            Pages.SoundList.Sample = () => ([new("a", "Speaker", false), new("b", "Headset Bluetooth", true)], "b");
            Flyout.Passive = menu => row.Children.Add(menu.Detach());
            try
            {
                foreach (Button icon in strip.Children) icon.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(200);
                if (row.Children.Count < 2 || ((Border)row.Children[1]).ActualHeight < 195) throw new InvalidOperationException("Pemilih keluaran suara kosong.");
                save(sheet, "dock-suara", null);
            }
            finally { Flyout.Passive = null; Pages.SoundList.Sample = null; sheet.Close(); }
        }

        foreach (bool light in new[] { false, true })
        {
            string file = light ? "dock-beban-terang" : "dock-beban-gelap";
            if (!wanted(file)) continue;
            var theme = app.Settings.Current.Theme;
            app.Settings.Update(s => s.Theme = light ? NotchTheme.Light : NotchTheme.Dark);
            // Satu menit contoh: beban naik, suhu menyusul, lalu kipasnya mengejar.
            var stats = app.Stats;
            for (int i = 0; i <= LoadHistory.Seconds; i++)
            {
                var at = DateTime.Now.AddSeconds(i - LoadHistory.Seconds);
                double busy = 18 + 55 / (1 + Math.Exp((25 - i) / 4.0)), wave = Math.Sin(i * 1.3) * 5 + Math.Sin(i * 0.45) * 4;
                stats.CpuPast.Add(at, busy + wave);
                stats.MemoryPast.Add(at, 48 + i / 20.0);
                stats.TemperaturePast.Add(at, 58 + 26 / (1 + Math.Exp((32 - i) / 5.0)));
                stats.GpuTemperaturePast.Add(at, 50 + 15 / (1 + Math.Exp((36 - i) / 6.0)));
                stats.GpuPast[0].Add(at, Math.Clamp(busy * 0.8 - wave, 0, 100));
                stats.GpuPast[1].Add(at, 8 + wave / 2);
                stats.FanPast[0].Add(at, 2300 + 1900 / (1 + Math.Exp((40 - i) / 4.0)));
                stats.FanPast[1].Add(at, 2500 + 2000 / (1 + Math.Exp((40 - i) / 4.0)));
            }
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), notepad = System.IO.Path.Combine(windows, "System32", "notepad.exe"), explorer = System.IO.Path.Combine(windows, "explorer.exe");
            LoadPanel.Sample = (
            [
                new("game", @"C:\Contoh\Permainan dengan nama yang panjang sekali.exe", 31.4, 3_900_000_000, 38), new("explorer", explorer, 6.2, 420_000_000, 1.4), new("notepad", notepad, 2.8, 96_000_000, 0),
                new(AppUse.Windows, "", 2.1, 1_900_000_000, 0.9), new("MsMpEng", "", 1.2, 310_000_000, 0), new("kecil", @"C:\Contoh\kecil.exe", 0.6, 24_000_000, 0),
            ], [.. Enumerable.Range(0, 16).Select(i => 50 + 45 * Math.Sin(i * 1.9))], [new(1, "", notepad, "Contoh", false, ""), new(2, "", explorer, "Contoh", false, "")]);
            var row = new WrapPanel { Width = 1010 };
            var sheet = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -9000, Top = 0, SizeToContent = SizeToContent.WidthAndHeight, Content = row };
            sheet.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
            var strip = new StatusStrip(app, host, sheet, false);
            strip.Build([BarItem.Cpu, BarItem.Ram, BarItem.Gpu, BarItem.Temperature, BarItem.Fan], 34);
            var holder = new Grid { Width = 0, Height = 0, Children = { strip } };
            row.Children.Add(holder);
            sheet.Show();
            var cards = new List<Border>();
            Flyout.Passive = menu => cards.Add(menu.Detach());
            try
            {
                foreach (Button icon in strip.Children) icon.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                foreach (var card in cards) { card.VerticalAlignment = VerticalAlignment.Top; row.Children.Add(card); }
                await Task.Delay(700);
                var texts = cards.Select(c => string.Join('|', Down<TextBlock>(c).Where(t => t.IsVisible).Select(t => t.Text))).ToList();
                if (cards.Count != 5 || texts.Distinct().Count() != 5 || cards.Any(c => Math.Abs(c.ActualWidth - LoadPanel.Width) > 1)) throw new InvalidOperationException("Panel beban tidak lengkap atau isinya sama.");
                // Tombol tutup bertanya dulu, dan hanya ada pada aplikasi yang punya jendela.
                var closers = Down<Button>(cards[0]).Where(b => b.IsVisible && b.Content is "\uE711").ToList();
                if (closers.Count != 2) throw new InvalidOperationException($"Tombol tutup: {closers.Count}.");
                closers[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
                if (closers[0].IsVisible || !Down<Button>(cards[0]).Any(b => b.IsVisible && Equals(b.Content, T("Tutup?")))) throw new InvalidOperationException("Tutup tidak bertanya dulu.");
                save(sheet, file, null);
            }
            finally
            {
                (Flyout.Passive, LoadPanel.Sample) = (null, null);
                sheet.Close();
                app.Settings.Update(s => s.Theme = theme);
            }
        }

        // Klik berulang pada satu ikon: buka, kecilkan, buka lagi. Di desktop tersembunyi tidak ada kabar perpindahan fokus,
        // sama seperti saat fokusnya jatuh ke taskbar yang disembunyikan, jadi jendela yang mengecil masih tercatat sebagai yang aktif.
        if (wanted("dock-klik") && Environment.GetEnvironmentVariable("LEKUK_TERSEMBUNYI") == "1")
        {
            using var program = System.Diagnostics.Process.Start(System.IO.Path.Combine(Environment.SystemDirectory, "charmap.exe"))!;
            try
            {
                nint handle = 0;
                for (int i = 0; i < 50 && handle == 0; i++) { await Task.Delay(100); program.Refresh(); handle = program.MainWindowHandle; }
                var sample = new KnownApp("Contoh", program.MainModule!.FileName, program.MainModule.FileName);
                var running = new RunningApp(sample, [new(handle, "", sample.Path, "Contoh", false, "")]);
                host.Running.Show(new([sample]), [running], handle);
                var states = new List<bool>();
                for (int i = 0; i < 4; i++)
                {
                    host.Actions.Switch(running);
                    await Task.Delay(600);
                    states.Add(AppWindows.IsMinimized(handle));
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(app.Folder, "klik.txt"), $"{(handle != 0 && states.SequenceEqual([true, false, true, false]) ? "OK   " : "GAGAL")} klik berulang di Dock, mengecil: {string.Join(' ', states)}");
            }
            finally { program.Kill(); }
        }

        // Panel sungguhan dengan proses sungguhan; hanya di desktop tersembunyi, karena panelnya merebut fokus.
        if (wanted("dock-beban-hidup") && Environment.GetEnvironmentVariable("LEKUK_TERSEMBUNYI") == "1")
        {
            var sheet = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = 100, Top = 0, SizeToContent = SizeToContent.WidthAndHeight };
            sheet.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
            var strip = new StatusStrip(app, host, sheet, false);
            sheet.Content = strip;
            strip.Build([BarItem.Cpu, BarItem.Ram, BarItem.Gpu, BarItem.Temperature, BarItem.Fan], 34);
            sheet.Show();
            var (lines, self) = (new List<string>(), System.Diagnostics.Process.GetCurrentProcess());
            // Setelah pembukaannya selesai, supaya yang terukur hanya biaya selama panelnya dibiarkan terbuka.
            async Task<double> Cost()
            {
                await Task.Delay(1800);
                self.Refresh();
                var (cpu, clock) = (self.TotalProcessorTime, System.Diagnostics.Stopwatch.StartNew());
                await Task.Delay(4000);
                self.Refresh();
                return (self.TotalProcessorTime - cpu) / clock.Elapsed * 100;
            }
            lines.Add($"Tanpa panel: {await Cost():0.0}% satu inti");
            foreach (Button icon in strip.Children.OfType<Button>().ToList())
            {
                int before = LoadPanel.Reads;
                icon.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                double cost = await Cost();
                var panel = Flyout.On(sheet) ?? throw new InvalidOperationException($"Panel {icon.Tag} tidak terbuka.");
                int rows = Down<DockPanel>(panel.Card).Count(d => d.Height == 34 && d.IsVisible), reads = LoadPanel.Reads - before;
                panel.Close();
                await Task.Delay(400);
                int closed = LoadPanel.Reads;
                await Task.Delay(2200);
                lines.Add($"{(reads >= 3 && LoadPanel.Reads <= closed + 1 && (rows > 0 || icon.Tag is BarItem.Gpu) ? "OK   " : "GAGAL")} {icon.Tag}: {rows} aplikasi, {reads} bacaan, {LoadPanel.Reads - closed} setelah ditutup, {cost:0.0}% satu inti selama terbuka");
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(app.Folder, "beban.txt"), lines);
            sheet.Close();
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
            sheet.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/HanzDeck;component/Ui/Implicit.xaml", UriKind.Relative) });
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
            void Change(Action<AppSettings> change) { app.Settings.Update(change); window.Apply(); } // jendela contoh ini tidak diurus DockHost
            var above = new Point(spot.X, window.PlateArea.Top - 10);
            Check("area penahan Dock menjangkau atas alas", window.InputHitTest(above) is not null);
            // Ikon sistem di ujung Dock tetap tombol biasa; klik pada ikon aplikasi ditangani Dock.
            Change(s => (s.DockItems, s.DockSystem) = (keep, DockSystem.Always));
            await Task.Delay(400);
            bool Taken(DependencyObject? on)
            {
                var press = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent };
                (on as UIElement)?.RaiseEvent(press);
                return press.Handled;
            }
            var system = Down<StatusStrip>(window).SelectMany(Down<Button>).ToList();
            Check("ikon sistem di Dock menerima klik", system.Count > 4 && system.All(b => !Taken(b)) && Taken(Tile(t => t.Kind == DockKind.Trash)), $"{system.Count} tombol");
            Change(s => s.DockSystem = DockSystem.Wide);

            // Dua pemisah punya kunci yang sama; keduanya harus memegang ikonnya sendiri setelah isi lain berubah.
            Change(s => s.DockItems = DockItem.Separate(s.DockItems, 3));
            await Task.Delay(300);
            var lines2 = window.Tiles.Where(t => t.Kind == DockKind.Separator).ToList();
            Change(s => s.DockItems = [.. s.DockItems.Where(i => i.Kind != DockKind.Notes)]);
            await Task.Delay(300);
            Check("dua pemisah tidak dibuat ulang", lines2.Count == 2 && lines2.SequenceEqual(window.Tiles.Where(t => t.Kind == DockKind.Separator)), $"{lines2.Count} pemisah");

            // Isi lain hilang selagi satu ikon diseret.
            var held = Tile(t => t.Kind == DockKind.Trash);
            window.PointerDown(held, Middle(held));
            for (int i = 1; i <= 4; i++) { window.PointerMove(Middle(held) + new Vector(-6 * i, 0), true); await Task.Delay(16); }
            Change(s => s.DockItems = [s.DockItems[0], s.DockItems.First(i => i.Kind == DockKind.Trash)]);
            for (int i = 1; i <= 4; i++) { window.PointerMove(new(700 + i * 6, window.ActualHeight - 34), true); await Task.Delay(16); }
            window.PointerUp(null, System.Windows.Input.ModifierKeys.None);
            await Task.Delay(200);
            Check("isi berkurang selagi diseret", app.Settings.Current.DockItems.Any(i => i.Kind == DockKind.Trash), Order());

            // Melepas, mengubah hal lain, lalu mengembalikan: perubahan di antaranya tetap ada.
            Change(s => s.DockItems = keep);
            Alert? told = null;
            void Hear(Alert a) => told = a;
            app.Alerts.Raised += Hear;
            var gone = app.Settings.Current.DockItems.First(i => i.Target == known[1].Target);
            int place = Array.IndexOf(app.Settings.Current.DockItems, gone);
            host.Actions.Unpin(gone);
            app.Alerts.Raised -= Hear;
            Change(s => s.DockItems = [.. s.DockItems.Where(i => i.Kind != DockKind.Downloads)]);
            told?.Actions[0].Run();
            var after = app.Settings.Current.DockItems;
            Check("mengembalikan isi tidak membatalkan perubahan lain", after[place].Target == gone.Target && after.All(i => i.Kind != DockKind.Downloads), Order());
            host.Actions.Pin(known[1]);
            Check("menyematkan dua kali tidak menggandakan", app.Settings.Current.DockItems.Length == after.Length);
            Change(s => s.DockItems = [.. Enumerable.Range(0, DockItem.Most).Select(i => new DockItem(DockKind.App, $"{i}", $@"C:\contoh\{i}.exe"))]);
            host.Actions.Pin(known[1]);
            Check("Dock yang penuh tidak membuang isi lain", app.Settings.Current.DockItems.Length == DockItem.Most && app.Settings.Current.DockItems[^1].Name == $"{DockItem.Most - 1}");
            await Task.Delay(300);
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
            app.Settings.Update(s => (s.DockSystem, s.DockTray, s.DockFade) = (before.DockSystem, before.DockTray, before.DockFade));
        }
    }
}
