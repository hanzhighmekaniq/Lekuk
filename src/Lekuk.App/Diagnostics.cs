using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Core.Chat;
using Lekuk.Core.Control;
using Lekuk.Core.Daily;
using Lekuk.Core.Media;
using Lekuk.Core.Widgets;

namespace Lekuk.App;

/// <summary>Menu yang isinya bisa disegarkan tanpa muncul di layar.</summary>
internal sealed class ProbeMenu : System.Windows.Forms.ContextMenuStrip
{
    public void Probe() => OnOpening(new System.ComponentModel.CancelEventArgs());
}

/// <summary>Pengukuran nyata dan gambar tampilan dengan data contoh.</summary>
public static class Diagnostics
{
    public static async Task RunAsync(string folder, string mode)
    {
        int exitCode = 0;
        // Semua teks yang diminta selama memotret, untuk mencari yang belum diterjemahkan.
        var asked = new SortedSet<string>(StringComparer.Ordinal);
        if (mode == "--snapshot") L.Asked = text => { lock (asked) asked.Add(text); };
        try
        {
            Directory.CreateDirectory(folder);
            var app = App.CreateServices(folder);
            app.Settings.Update(s => s.LyricsOnline = false); // data contoh tidak boleh memicu jaringan
            var window = new NotchWindow(app) { IsOffscreen = mode is "--snapshot" or "--measure-ui" };
            window.Show();
            app.StartClock();
            await Task.Delay(1200);
            if (mode == "--snapshot") await SnapshotAsync(app, window, folder);
            else await PerformanceAsync(app, window, folder, mode is "--measure" or "--measure-ui");
        }
        catch (Exception ex)
        {
            exitCode = 1;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "galat.txt"), ex.ToString());
        }
        L.Asked = null;
        if (asked.Count > 0) File.WriteAllText(Path.Combine(folder, "teks.json"), JsonSerializer.Serialize(asked, JsonText.Options));
        Application.Current.Shutdown(exitCode);
    }

    private static async Task SnapshotAsync(AppServices app, NotchWindow window, string folder)
    {
        // LEKUK_FOTO membatasi gambar ke nama yang diawali atau memuat potongan teks ini, supaya pemeriksaan kecil tetap cepat.
        var only = (Environment.GetEnvironmentVariable("LEKUK_FOTO") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        Save(window, "tutup-biasa");
        window.Reveal();
        await Task.Delay(700);
        foreach (var page in app.Settings.Current.Pages) await Page(page, "kosong");

        SampleData.Fill(app);
        await Task.Delay(300);
        foreach (var page in app.Settings.Current.Pages) await Page(page, "isi");
        app.Settings.Update(s => s.MusicStyle = MusicStyle.Cassette);
        await Page(NotchPage.Music, "kaset");
        app.Settings.Update(s => s.MusicStyle = new AppSettings().MusicStyle);
        app.Media.ShowLyrics(Core.Media.Lyrics.FromPlain(string.Join('\n', Enumerable.Range(1, 14).Select(i => i % 5 == 0 ? "" : $"Baris ke-{i} dari lirik yang tidak punya penanda waktu"))), LyricsState.Found);
        await Page(NotchPage.Music, "lirik-polos");
        app.Media.ShowLyrics(SampleData.Lyrics, LyricsState.Found);
        app.Settings.Update(s => s.MusicStyle = MusicStyle.Cassette);
        app.Settings.Update(s => (s.PrayerStyle, s.WaterStyle) = (PrayerStyle.Ring, WaterStyle.Classic));
        await Page(NotchPage.Prayer, "cincin");
        app.Settings.Update(s => (s.CalendarWeekView, s.ControlSize) = (true, ControlSize.Small));
        await Page(NotchPage.Control, "kecil");
        app.Settings.Update(s => s.ControlOpacity = 40);
        await Page(NotchPage.Control, "tembus");
        app.Settings.Update(s => (s.ControlSize, s.ControlOpacity) = (ControlSize.Large, 100));
        await Page(NotchPage.Control, "besar");
        Find<Pages.ControlPage>(NotchPage.Control).ShowPower(true);
        await Page(NotchPage.Control, "daya");
        await app.Search.PrepareAsync();
        foreach (var (text, kind) in new[] { ("kal", "hasil"), ("15% dari 80rb", "hitung"), ("100 usd", "kurs"), ("50rb ke ringgit", "kurs-tujuan") })
        {
            if (!Wanted($"Search-{kind}")) continue;
            Find<Pages.SearchPage>(NotchPage.Search).Search(text);
            await Task.Delay(700);
            await Page(NotchPage.Search, kind);
        }
        var chat = Find<Pages.ChatPage>(NotchPage.Chat);
        SampleData.Chat(app, answered: false);
        await Page(NotchPage.Chat, "menunggu");
        SampleData.Chat(app, answered: true);
        await Page(NotchPage.Chat, "jawaban");
        app.Chat.Talk.Ask("Kalau berkasnya 10 GB?", "Claude Opus 5.6");
        app.Chat.Talk.Fail(ChatError.NoCredit);
        app.Chat.Use(ChatProvider.Claude);
        await Page(NotchPage.Chat, "gagal");
        chat.Choose(true);
        await Page(NotchPage.Chat, "model");
        app.Chat.Use(ChatProvider.Gemini);
        await Page(NotchPage.Chat, "model-tanpa-kunci");
        app.Chat.Use(ChatProvider.Claude);
        Find<Pages.TranslatePage>(NotchPage.Translate).Set("Selamat pagi! Besok kita ketemu jam 10 di ruang Melati ya.\n\nTolong bawa catatan rapat minggu lalu.", new("id", "en", "Good morning! Let's meet tomorrow at 10 in the Melati room.\n\nPlease bring the notes from last week's meeting."));
        await Page(NotchPage.Translate, "hasil");
        app.Prompter.Set(SampleData.Script);
        await Page(NotchPage.Prompter, "naskah");
        if (Wanted("Color-hidup"))
        {
            Find<Pages.ColorPage>(NotchPage.Color).ShowSample(SampleData.Camera());
            await Page(NotchPage.Color, "hidup");
        }
        app.Hud.Show(HudService.Volume(app.System.Audio));
        await Page(NotchPage.System, "indikator");
        await Page(NotchPage.Calendar, "pekan");
        await Page(NotchPage.Water, "klasik");
        app.Settings.Update(s => (s.HomeWide, s.Shortcuts) = (true, [.. s.Shortcuts, new("Notepad", Path.Combine(Environment.SystemDirectory, "notepad.exe"))]));
        await Page(NotchPage.Home, "lebar");

        app.Timers.Change((s, t) => { s.Pomodoro.Phase = Core.Time.PomodoroPhase.Focus; s.Pomodoro.FocusDone = 2; s.Pomodoro.Clock.Start(t); s.Pomodoro.Clock.EndsAt = t.AddMinutes(16.4); });
        foreach (var (tab, kind) in new[] { ("PomodoroTab", "pomodoro"), ("StopwatchTab", "stopwatch") })
        {
            var timer = Find<Pages.TimerPage>(NotchPage.Timer);
            app.Timers.Change((s, t) => { if (kind == "stopwatch") { s.Stopwatch.Before = TimeSpan.FromSeconds(95.4); s.Stopwatch.Laps = [TimeSpan.FromSeconds(31.2), TimeSpan.FromSeconds(64.8)]; } });
            ((System.Windows.Controls.RadioButton)timer.FindName(tab)).IsChecked = true;
            await Page(NotchPage.Timer, kind);
        }
        app.Settings.Update(s => (s.PomodoroStyle, s.ShelfStyle, s.AlertVolume) = (PomodoroStyle.Wheel, ShelfStyle.Classic, 0));
        ((System.Windows.Controls.RadioButton)Find<Pages.TimerPage>(NotchPage.Timer).FindName("PomodoroTab")).IsChecked = true;
        await Page(NotchPage.Timer, "roda");
        await Page(NotchPage.Shelf, "klasik");
        foreach (string part in new[] { "Adding", "Missing" }) ((UIElement)Find<Pages.ShelfPage>(NotchPage.Shelf).FindName(part)).Visibility = Visibility.Visible;
        ((System.Windows.Controls.TextBlock)Find<Pages.ShelfPage>(NotchPage.Shelf).FindName("Missing")).Text = T("Alamat ini tidak ditemukan.");
        await Page(NotchPage.Shelf, "alamat");

        typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window.MoreButton, null);
        await Task.Delay(420);
        Save(window, "hal-99-semua");
        window.SelectPage(NotchPage.Home);
        if (Wanted("klik-notifikasi"))
        {
            int invoked = 0;
            app.Alerts.Show(new("Contoh", "Periksa seluruh bidang klik", "\uE91C") { Sound = AlertSound.None, Clicked = () => invoked++ });
            await Task.Delay(620);
            var alert = window.AlertCard;
            double w = alert.ActualWidth, h = alert.ActualHeight;
            foreach (var at in new Point[] { new(7, h / 2), new(40, h / 2), new(w / 2, 4), new(92, h / 2), new(105, h - 6) })
            {
                var hit = alert.InputHitTest(at) as DependencyObject;
                while (hit is not null and not Button) hit = VisualTreeHelper.GetParent(hit);
                if (hit != alert.Whole) throw new InvalidOperationException($"Kartu tidak bisa diklik di {at}.");
            }
            Save(window, "klik-notifikasi");
            alert.Whole.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (invoked != 1) throw new InvalidOperationException("Aksi klik kartu harus dijalankan sekali.");
        }
        if (only.Length == 0 || only.Any(o => "pesan-tutup-tangkap".Contains(o.Split('-')[0])))
        {
        app.Alerts.Show(new(T("Sesi fokus selesai"), T("Jeda {0} menit.", 5), "\uE916") { Actions = [new(T("Mulai"), () => { }), new(T("Nanti"), () => { })] });
        await Task.Delay(500);
        Save(window, "pesan-kartu");
        window.Controller.ForceClose();
        await Task.Delay(700);
        FanSetup.Invite(app);
        await Task.Delay(500);
        Save(window, "pesan-kipas");
        window.Controller.ForceClose();
        await Task.Delay(700);
        app.Updates.Set(new Release(new(9, 9, 9), Release.Page, 66_400_000, ""));
        app.Updates.Offer();
        await Task.Delay(500);
        Save(window, "pesan-pembaruan");
        window.Controller.ForceClose();
        await Task.Delay(700);
        app.Reminders.Ring(app.Reminders.Book.Items[0]);
        await Task.Delay(900);
        Save(window, "pesan-pengingat");
        window.Controller.ForceClose();
        await Task.Delay(700);
        app.Settings.Update(s => s.AlertStyle = AlertStyle.Line);
        app.Alerts.Show(new(T("Timer selesai"), T("{0} sudah berlalu.", "10 menit"), "\uE916"));
        await Task.Delay(600);
        Save(window, "pesan-baris");
        window.Controller.ForceClose();
        await Task.Delay(700);
        Save(window, "tutup-timer");
        app.Timers.Change((s, _) => s.Pomodoro.Reset(app.Timers.Plan));
        await Task.Delay(400);
        Save(window, "tutup-kegiatan");
        foreach (var (message, kind) in new[] { (HudService.Volume(app.System.Audio), "volume"), (new HudMessage("\uE945", T("Mengisi daya"), Value: "76%"), "daya"), (new HudMessage("\uF384", T("Internet terputus"), Warn: true), "jaringan") })
        {
            app.Hud.Show(message);
            await Task.Delay(450);
            Save(window, $"tutup-indikator-{kind}");
        }
        app.Settings.Update(s => s.AlertStyle = AlertStyle.Card);
        var shot = CaptureService.Crop(new(new(0, 0, 400, 250), Enumerable.Range(0, 400 * 250 * 4).Select(i => (byte)(i % 4 == 3 ? 255 : i / 1600 % 256)).ToArray()), new(0, 0, 400, 250));
        app.Alerts.Show(new(T("Tangkapan layar disalin dan disimpan"), "400 × 250", "\uE722") { Sound = AlertSound.None, Picture = shot, Actions = [new(T("Buka"), () => { }), new(T("Lihat di folder"), () => { }), new(T("Taruh di rak"), () => { })] });
        await Task.Delay(700);
        Save(window, "pesan-tangkapan");
        window.Controller.ForceClose();
        await Task.Delay(600);
        await OverlayAsync(shot);
        }

        if (Wanted("lirik-karaoke"))
        {
            app.Settings.Update(s => s.ShowAiInBar = false);
            foreach (var (kind, at, light, glow) in new[] { ("baris", 83.0, false, true), ("panjang", 93.5, false, true), ("terang", 83.0, true, true), ("arab", 108.0, false, true), ("polos", 83.0, false, false) })
            {
                app.Settings.Update(s => (s.Theme, s.LyricsGlow) = (light ? NotchTheme.Light : NotchTheme.Dark, glow));
                app.Media.Set(app.Media.Current! with { IsPlaying = true, Position = TimeSpan.FromSeconds(at), PositionAt = DateTimeOffset.Now }, SampleData.Cover());
                app.Media.ShowLyrics(SampleData.Song, LyricsState.Found);
                window.SelectPage(NotchPage.Music);
                if (!window.Controller.IsPinned) window.Reveal();
                await Task.Delay(900);
                Save(window, $"lirik-karaoke-{kind}-buka");
                window.Controller.ForceClose();
                await Task.Delay(900);
                window.TickNow();
                await Task.Delay(350);
                Save(window, $"lirik-karaoke-{kind}-tutup");
            }
            // Beban menyalakan huruf dibandingkan dengan lirik biasa, dalam persen satu inti.
            var costs = new List<string>();
            var self = Process.GetCurrentProcess();
            foreach (bool open in new[] { false, true })
            foreach (bool glow in new[] { false, true, false, true })
            {
                app.Settings.Update(s => s.LyricsGlow = glow);
                if (window.Controller.IsOpen != open) { if (open) window.Reveal(); else window.Controller.ForceClose(); }
                app.Media.Set(app.Media.Current! with { Position = TimeSpan.FromSeconds(91), PositionAt = DateTimeOffset.Now }, SampleData.Cover());
                await Task.Delay(900);
                window.TickNow();
                self.Refresh();
                var (cpu, clock) = (self.TotalProcessorTime, Stopwatch.StartNew());
                await Task.Delay(3500);
                self.Refresh();
                costs.Add($"{(open ? "terbuka" : "tertutup")} {(glow ? "karaoke" : "biasa")}: {(self.TotalProcessorTime - cpu) / clock.Elapsed * 100:0.0}%");
            }
            File.WriteAllLines(Path.Combine(folder, "lirik-beban.txt"), costs);
            if (window.Controller.IsOpen) window.Controller.ForceClose();
            app.Settings.Update(s => (s.Theme, s.LyricsGlow, s.ShowAiInBar) = (new AppSettings().Theme, true, true));
            app.Media.ShowLyrics(SampleData.Lyrics, LyricsState.Found);
        }

        // Bagian yang banyak menunggu dilewati bila gambarnya tidak diminta.
        if (Wanted("lirik-melayang"))
        {
        var before = app.Settings.Current.Clone();
        foreach (var (kind, change) in new (string, Action<AppSettings>)[]
        {
            ("teks", _ => { }),
            ("teks-ditunjuk", _ => { }),
            ("kaca", s => (s.LyricsBack, s.LyricsHeader) = (LyricsBack.Glass, LyricsHeader.Always)),
            ("kaca-kiri", s => (s.LyricsCentered, s.LyricsInk, s.LyricsLines) = (false, LyricsInk.Cover, 7)),
            ("polos", s => (s.LyricsBack, s.LyricsCentered, s.LyricsInk, s.LyricsLines, s.LyricsHeader) = (LyricsBack.Solid, true, LyricsInk.Accent, 3, LyricsHeader.Hover)),
            ("satu", s => (s.LyricsBack, s.LyricsInk, s.LyricsLines) = (LyricsBack.None, LyricsInk.White, 1)),
        })
        {
            app.Settings.Update(s => { s.FloatingLyrics = true; change(s); });
            app.Media.Set(app.Media.Current! with { IsPlaying = true, Position = TimeSpan.FromSeconds(kind == "kaca-kiri" ? 92 : 84.4), PositionAt = DateTimeOffset.Now }, SampleData.Cover());
            app.Media.ShowLyrics(SampleData.Song, LyricsState.Found);
            var lyrics = new FloatingLyrics(app) { IsOffscreen = true, Pointed = kind.EndsWith("ditunjuk") };
            lyrics.Update();
            await Task.Delay(1000);
            Save(lyrics, "lirik-melayang-" + kind, new LinearGradientBrush(Color.FromRgb(0xF2, 0xB2, 0x6B), Color.FromRgb(0x3B, 0x5B, 0x92), 35));
            if (kind == "teks")
            {
                // Tepat di tengah geseran ke baris berikutnya.
                app.Media.Set(app.Media.Current! with { Position = TimeSpan.FromSeconds(85.9), PositionAt = DateTimeOffset.Now }, SampleData.Cover());
                lyrics.Update();
                await Task.Delay(330);
                Save(lyrics, "lirik-melayang-geser", new LinearGradientBrush(Color.FromRgb(0xF2, 0xB2, 0x6B), Color.FromRgb(0x3B, 0x5B, 0x92), 35));
            }
            lyrics.Close();
        }
        app.Settings.Replace(before);
        app.Media.ShowLyrics(SampleData.Lyrics, LyricsState.Found);
        }

        await Docking.DockSamples.RunAsync(app, Wanted, Save);
        await DeskAsync();
        await WidgetsAsync();
        if (Wanted("bentuk")) await LooksAsync();
        if (Wanted("kenalan"))
        {
            app.Settings.Update(s => s.Fps = 60);
            var intro = new IntroWindow(app, true) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0 };
            intro.Show();
            for (int i = 0; i < intro.StepCount; i++)
            {
                intro.Go(i);
                await Task.Delay(1300);
                Save(intro, $"kenalan-{i + 1}");
            }
            intro.Close();
            var tour = new TourWindow(window, app.Settings.Current) { Fixed = (-9000, 0), ShowActivated = false };
            tour.Begin();
            for (int i = 0; i < 5; i++)
            {
                tour.Go(i);
                await Task.Delay(700);
                Save(tour, $"kenalan-tur-{i + 1}");
                if (i is 1 or 2) Save(window, $"kenalan-tur-{i + 1}-notch");
            }
            tour.Close();
        }
        // Di luar layar supaya tidak menutupi pekerjaan pengguna.
        var settings = new SettingsWindow(app) { ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0 };
        settings.Show();
        if (Wanted("judul-pengaturan"))
        {
            // RenderTargetBitmap hanya memotret isi WPF. Sertakan bingkai yang digambar Windows.
            var original = app.Settings.Current.Theme;
            var hwnd = new System.Windows.Interop.WindowInteropHelper(settings).Handle;
            foreach (var theme in new[] { NotchTheme.Dark, NotchTheme.Light, NotchTheme.Windows, NotchTheme.Custom })
            {
                app.Settings.Update(s => s.Theme = theme);
                await Task.Delay(300);
                if (await Task.Run(() => Windows.WindowPicture.Read(hwnd, 2000)) is not { } shot) continue;
                var frame = Images.FromPixels(shot.Data, shot.Width, shot.Height);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(frame, new Int32Rect(0, 0, shot.Width, Math.Min(shot.Height, 142)))));
                using var file = File.Create(Path.Combine(folder, $"judul-pengaturan-{theme}.png"));
                encoder.Save(file);
            }
            app.Settings.Update(s => s.Theme = original);
        }
        for (int i = 0; i < settings.SectionCount; i++)
        {
            if (!Wanted($"atur-{i:00}-{SettingsWindow.SectionTitles[i]}")) continue;
            settings.Select(i);
            await Task.Delay(250);
            Save(settings, $"atur-{i:00}");
        }
        if (Wanted("periksa")) File.WriteAllLines(Path.Combine(folder, "periksa.txt"), await CheckAsync());
        if (Wanted("data-baru")) File.WriteAllLines(Path.Combine(folder, "periksa-data.txt"), await NewerAsync());
        settings.Close();

        // Tugas berulang, pengingat terlewat, unduhan, dan cadangan.
        async Task<List<string>> NewerAsync()
        {
            var lines = new List<string>();
            void Check(string name, bool ok, string detail = "") => lines.Add($"{(ok ? "OK   " : "GAGAL")} {name} {detail}");

            settings.Select("Umum");
            await Task.Delay(300);
            settings.UpdateLayout();
            settings.Scroll.ScrollToEnd();
            await Task.Delay(300);
            Save(settings, "data-baru-cadangan");
            bool made = await app.Backup.CreateAsync();
            string? wrong = await app.Backup.RestoreAsync(Path.Combine(folder, "contoh.ics")), right = await app.Backup.RestoreAsync(app.Backup.Last!.Path);
            Check("cadangan dibuat, berkas lain ditolak, dan pemulihan menunggu dimulai ulang", made && wrong is not null && right is null && File.Exists(Path.Combine(folder, "pulihkan", "siap")), $"{app.Backup.Last.Size} byte, {wrong}, {right}");
            Core.Daily.Backups.Discard(folder);

            app.Settings.Update(s => (s.ShowMusicInBar, s.ShowAiInBar, s.ShowTimerInBar, s.PrayerInBar) = (false, false, false, false));
            window.Controller.ForceClose();
            app.Alerts.SeeAll();
            await Task.Delay(500);
            // Tidak dilihat sampai waktunya habis.
            app.Alerts.Show(new(T("Timer selesai"), "", "\uE916") { Sound = AlertSound.None, Persistent = true, Pulse = true });
            await Task.Delay(700);
            Save(window, "data-baru-denyut");
            window.OnAlertTimeout();
            await Task.Delay(500);
            int missed = app.Alerts.Missed;
            app.Settings.Update(s => s.QuietMode = true);
            app.Alerts.Show(new(T("Contoh peringatan")) { Persistent = true });
            app.Alerts.Show(new(T("Contoh peringatan")));
            window.TickNow();
            Check("pengingat penting yang tidak dilihat atau datang saat mode tenang ditandai", (missed, app.Alerts.Missed, window.Idle.MissedText.Text) == (1, 2, "2"), $"{missed} {app.Alerts.Missed} {window.Idle.MissedText.Text}");
            await Task.Delay(300);
            Save(window, "data-baru-terlewat");

            app.Settings.Update(s => s.PeekWhenDone = true);
            var session = app.Ai.Sessions.Ordered().First(x => x.State == AiState.Done);
            window.OnAiChanged(session);
            bool silent = !window.Controller.IsOpen;
            app.Settings.Update(s => s.QuietMode = false);
            window.OnAiChanged(session);
            Check("notch tidak terbuka sendiri dalam mode tenang", silent && window.Controller.IsOpen == !app.IsFullscreen, $"{silent} {window.Controller.IsOpen}, layar penuh {app.IsFullscreen}");
            if (!window.Controller.IsPinned) window.Reveal();

            window.SelectPage(NotchPage.Tasks);
            await Task.Delay(500);
            bool bell = window.MissedButton.IsVisible;
            window.SelectPage(NotchPage.Notifications);
            await Task.Delay(400);
            bool kept = app.Alerts.Missed == 2 && !window.MissedButton.IsVisible;
            Save(window, "data-baru-daftar");
            window.SelectPage(NotchPage.Tasks);
            await Task.Delay(60);
            Save(window, "data-baru-geser");
            Check("lonceng hilang setelah daftarnya dilihat", bell && kept && app.Alerts.Missed == 0 && !window.MissedButton.IsVisible, $"{bell} {kept} {app.Alerts.Missed}");

            var tasks = window.PageHost.Children.OfType<Pages.TasksPage>().Single();
            app.Tasks.Change((b, _) => { foreach (var t in b.Open.ToList()) if (t.Repeat is null) b.Delete(t.Id); });
            await Task.Delay(300);
            Save(window, "data-baru-tugas");
            var repeating = app.Tasks.Book.Open.Single();
            var line = (FrameworkElement)tasks.List.Children[1];
            var tick = Find(line)!;
            tick.IsChecked = true;
            var next = app.Tasks.Book.Open.Single();
            bool held = tasks.List.Children.Contains(line);
            await Task.Delay(430);
            double closing = line.ActualHeight;
            Save(window, "data-baru-selesai");
            await Task.Delay(600);
            Check("baris yang selesai menutup dulu, lalu jadwal berikutnya muncul", held && closing > 0 && closing < 38 && !tasks.List.Children.Contains(line) && next.When > repeating.When && next.Repeat == repeating.Repeat && app.Tasks.Book.DoneToday > 0,
                $"tinggi {closing:0}, {repeating.When:ddd dd/MM HH:mm} -> {next.When:ddd dd/MM HH:mm}");
            Save(window, "data-baru-berikutnya");

            window.Controller.ForceClose();
            await Task.Delay(500);
            app.Updates.SetPercent(42);
            await Task.Delay(400);
            Save(window, "data-baru-unduh");
            Check("persentase unduhan tampil di notch tertutup", window.Idle.Center.Text.Contains("42"), window.Idle.Center.Text);
            app.Updates.SetPercent(null);

            // Widget sungguhan muncul di desktop, jadi hanya diperiksa di desktop Windows terpisah yang tidak terlihat.
            if (Environment.GetEnvironmentVariable("LEKUK_TERSEMBUNYI") == "1")
            {
                int Open() => Application.Current.Windows.OfType<Widgets.WidgetWindow>().Count();
                app.Settings.Update(s => (s.WidgetsOn, s.Widgets) = (true, []));
                using var host = new Widgets.WidgetHost(app);
                foreach (var kind in new[] { WidgetKind.Tasks, WidgetKind.Music, WidgetKind.Overview }) Widgets.WidgetHost.Add(app, kind, WidgetSize.Small);
                await Task.Delay(500);
                int opened = Open();
                Widgets.WidgetHost.Remove(app, app.Settings.Current.Widgets[1].Id);
                int during = Open();
                await Task.Delay(450);
                int after = Open();
                app.Settings.Update(s => s.WidgetsOn = false);
                app.Settings.Update(s => s.WidgetsOn = true); // dinyalakan lagi selagi yang lama masih menutup
                await Task.Delay(600);
                Check("widget muncul dan menutup dengan gerakan, tanpa jendela yang tertinggal", (opened, during, after, Open()) == (3, 3, 2, 2), $"{opened} {during} {after} {Open()}");

                window.OnAiChanged(session);
                Check("di luar mode tenang notch tetap mengintip", window.Controller.IsOpen || app.IsFullscreen, $"layar penuh {app.IsFullscreen}");
            }
            return lines;

            static CheckBox? Find(DependencyObject root)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                    if (VisualTreeHelper.GetChild(root, i) is var child && (child as CheckBox ?? Find(child)) is { } found) return found;
                return null;
            }
        }

        // Hal yang tidak terlihat di gambar.
        async Task<List<string>> CheckAsync()
        {
            var lines = new List<string>();
            void Check(string name, bool ok, string detail = "") => lines.Add($"{(ok ? "OK   " : "GAGAL")} {name} {detail}");
            var sizes = Enum.GetValues<ControlSize>().SelectMany(size =>
            {
                app.Settings.Update(s => s.ControlSize = size);
                return app.Settings.Current.Pages.Select(page => { window.SelectPage(page); return (page, window.OpenContent.Width); });
            }).ToList();
            app.Settings.Update(s => s.ControlSize = new AppSettings().ControlSize);
            Check("semua halaman notch selebar yang sama", sizes.All(x => x.Width == NotchRules.PanelWidth), string.Join(' ', sizes.Where(x => x.Width != NotchRules.PanelWidth).Distinct()));

            string[] Labels() => [.. settings.RowLabels];
            DockItem[] three = [new(DockKind.App, "Satu", "1.exe"), new(DockKind.App, "Dua", "2.exe"), new(DockKind.App, "Tiga", "3.exe")];
            app.Settings.Update(s => (s.DockSeeded, s.DockItems) = (true, three));
            settings.Select("Dock");
            await Task.Delay(250);
            string before = string.Join(' ', Labels().Where(l => l is "Satu" or "Dua" or "Tiga"));
            app.Settings.Update(s => s.DockItems = [three[2], three[0]]); // seperti saat ikonnya diseret di Dock
            await Task.Delay(250);
            string after = string.Join(' ', Labels().Where(l => l is "Satu" or "Dua" or "Tiga"));
            Check("daftar di pengaturan mengikuti perubahan dari luar", (before, after) == ("Satu Dua Tiga", "Tiga Satu"), $"{before} -> {after}");

            app.Settings.Update(s => s.DockItems = three);
            await Task.Delay(250);
            settings.UpdateLayout();
            settings.Scroll.ScrollToEnd();
            string Names() => string.Join(' ', app.Settings.Current.DockItems.Select(i => i.Name));
            var sorter = settings._sorter!;
            sorter.Hold(0);
            sorter.Drag(8);
            sorter.Drag(70);
            await Task.Delay(260);
            if (Wanted("geser-urutan")) Save(settings, "geser-urutan");
            sorter.Drop(false);
            await Task.Delay(300);
            string cancelled = Names();
            sorter.Hold(0);
            sorter.Drag(70);
            sorter.Drop(true);
            await Task.Delay(500);
            string dropped = Names();
            settings._sorter!.Hold(2);
            settings._sorter.Drag(-400);
            settings._sorter.Drop(true);
            await Task.Delay(500);
            Check("baris digeser ke urutan baru, dan batal mengembalikannya", (cancelled, dropped, Names()) == ("Satu Dua Tiga", "Dua Satu Tiga", "Tiga Dua Satu"), $"{cancelled} | {dropped} | {Names()}");

            var earlier = app.Media.Current;
            app.Settings.Update(s => (s.FloatingLyrics, s.FloatingLyricsLocked) = (true, true));
            app.Media.Set(earlier! with { IsPlaying = true, Position = TimeSpan.FromSeconds(84), PositionAt = DateTimeOffset.Now }, SampleData.Cover());
            app.Media.ShowLyrics(SampleData.Song, LyricsState.Found);
            var floating = new FloatingLyrics(app) { IsOffscreen = true };
            floating.Update();
            bool Through() => Windows.OverlayWindow.IsClickThrough(new System.Windows.Interop.WindowInteropHelper(floating).Handle);
            using (var menu = new ProbeMenu())
            {
                var item = TrayIcon.AddLyricsLock(menu, app.Settings);
                menu.Probe();
                string locked = $"{item.Text} {Through()}";
                item.PerformClick();
                await Task.Delay(300);
                menu.Probe();
                string freed = $"{item.Text} {Through()}";
                app.Settings.Update(s => s.FloatingLyrics = false);
                menu.Probe();
                Check("kunci lirik melayang dibuka dari menu ikon", (locked, freed, item.Available) == (T("Buka kunci lirik melayang") + " True", T("Kunci lirik melayang") + " False", false), $"{locked} | {freed} | {item.Available}");
            }
            floating.Close();
            app.Media.Set(earlier, SampleData.Cover());
            app.Media.ShowLyrics(SampleData.Lyrics, LyricsState.Found);

            // Tulisan sekecil teks aplikasi biasa, diperbesar seperti saat dibaca dari layar.
            var page = new DrawingVisual();
            using (var dc = page.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 420, 70));
                dc.DrawText(new FormattedText("Rapat dimulai pukul 10.30\nBawa laporan 2026", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.Black, 1), new Point(12, 12));
            }
            var paper = new RenderTargetBitmap(840, 140, 192, 192, PixelFormats.Pbgra32);
            paper.Render(page);
            string words = Windows.ScreenText.IsMissing ? "tidak terpasang" : (await Windows.ScreenText.ReadAsync(Images.Pixels(paper), 840, 140)).ReplaceLineEndings("|");
            Check("teks di gambar terbaca", words is "Rapat dimulai pukul 10.30|Bawa laporan 2026" or "tidak terpasang", words);

            bool Typing() { app.Passwords.Set(true); window.TickNow(); return window.Idle.Eyes is { IsVisible: true, IsShut: true } && window.Idle.Center.Visibility != Visibility.Visible; }
            app.Settings.Update(s => (s.IdleEyes, s.CenterSlot, s.ShowMusicInBar, s.ShowTimerInBar, s.ShowAiInBar, s.PrayerInBar) = (true, IdleSlot.Date, false, false, false, false));
            window.Controller.ForceClose();
            window.TickNow();
            bool hidden = !window.Idle.Eyes.IsVisible, shut = Typing();
            app.Passwords.Set(false);
            window.TickNow();
            Check("mata terpejam menggantikan isi tengah selama kata sandi, lalu isinya kembali", hidden && shut && !window.Idle.Eyes.IsVisible && window.Idle.Center is { IsVisible: true, Text.Length: > 3 }, $"{hidden} {shut}");
            app.Settings.Update(s => (s.IdleEyes, s.CenterSlot, s.ShowMusicInBar, s.ShowTimerInBar, s.ShowAiInBar, s.PrayerInBar) = (false, IdleSlot.Empty, true, true, true, true));

            app.Settings.Update(s => (s.Backdrop, s.GlassTint) = (NotchBackdrop.Glass, 20));
            var least = new List<double>();
            foreach (bool bright in new[] { true, false })
            {
                Docking.Glass.Sample = SampleData.Wall(bright);
                app.Settings.Update(_ => { });
                await Task.Delay(500);
                least.Add(window.Glassy.Tint);
            }
            Check("kaca di wallpaper terang dipekatkan, di wallpaper gelap mengikuti pilihan", least[0] > least[1] + 0.05 && least[0] < 0.95, $"{least[0]:0.00} {least[1]:0.00}");
            Docking.Glass.Sample = null;
            app.Settings.Update(s => (s.Backdrop, s.GlassTint) = (NotchBackdrop.Plain, 45));

            settings.Select("Kalender");
            settings.UpdateLayout();
            var calendar = Descendants(settings.RowsPanel).OfType<SettingsSwitch>()
                .Single(toggle => Equals(toggle.Tag, app.Settings.Current.Calendars[0].Id));
            bool enabled = app.Settings.Current.Calendars[0].Enabled;
            calendar.IsChecked = !enabled;
            bool switched = app.Settings.Current.Calendars[0].Enabled != enabled;
            calendar.IsChecked = enabled;
            Check("kalender dapat dimatikan dan dinyalakan kembali", switched && app.Settings.Current.Calendars[0].Enabled == enabled);

            settings.Find.Text = T("FPS animasi");
            settings.Sections.SelectedIndex = 0;
            await Task.Delay(300);
            Check("pencarian membuka baris yang sesuai", settings.SectionTitle.Text == T("Tampilan") && settings.Scroll.VerticalOffset > 0);
            if (Wanted("cari-pengaturan")) Save(settings, "cari-pengaturan");
            settings.Find.Clear();
            settings.UpdateLayout();
            CheckEditors();
            var colors = Descendants(settings.RowsPanel).OfType<RadioButton>().Where(b => b.Style == settings.FindResource("AccentChoice")).ToArray();
            colors[0].IsChecked = true;
            colors[1].IsChecked = true;
            Check("aksen berubah tanpa menutup jendela", app.Settings.Current.Accent == AppSettings.AccentChoices[1]);
            settings.ResetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            settings.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("urungkan pemulihan pengaturan", app.Settings.Current.Accent == AppSettings.AccentChoices[1] && !settings.UndoButton.IsVisible);

            var shared = app.Settings.Current.Clone();
            (shared.Accent, shared.DockSize) = (AppSettings.AccentChoices[3], 61);
            string dockBefore = string.Join('|', app.Settings.Current.DockItems.Select(i => i.Target));
            await settings.UseCodeAsync("Nih setelanku: " + LayoutCode.Write(shared) + " coba ya");
            settings.Select("Umum");
            await Task.Delay(250);
            settings.Scroll.ScrollToEnd();
            await Task.Delay(250);
            if (Wanted("kode-setelan")) Save(settings, "kode-setelan");
            var used = (app.Settings.Current.Accent, app.Settings.Current.DockSize, settings.UndoButton.Visibility);
            settings.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("setelan dari kode dipakai dan bisa diurungkan", used == (shared.Accent, 61, Visibility.Visible) && app.Settings.Current.DockSize != 61 && dockBefore == string.Join('|', app.Settings.Current.DockItems.Select(i => i.Target)), $"{used}");
            await settings.UseCodeAsync("halo");
            Check("pesan tanpa kode tidak mengubah apa pun", app.Settings.Current.DockSize != 61 && settings.Status.Text == T("Tidak ada kode setelan di clipboard. Salin pesannya dulu, lalu coba lagi."));

            settings.Width = settings.MinWidth;
            settings.Height = 560;
            app.Settings.Update(s => (s.Theme, s.Style) = (NotchTheme.Light, NotchStyle.Floating));
            for (int i = 0; i < settings.SectionCount; i++)
            {
                settings.Select(i);
                await Task.Delay(45);
                settings.UpdateLayout();
                if (SettingsWindow.SectionTitles[i] == "Tampilan") CheckEditors();
                if (SettingsWindow.SectionTitles[i] == "Harian")
                {
                    var hours = Descendants(settings.RowsPanel).OfType<Slider>().ToList();
                    var from = hours.Single(slider => slider.Maximum == 22);
                    var until = hours.Single(slider => slider.Maximum == 24);
                    from.Value = 22;
                    until.Value = 8;
                    Check("jam akhir mengikuti batas jam mulai", until.Value == 23 && app.Settings.Current.WaterTo == 23);
                }
                var clipped = Descendants(settings.RowsPanel).OfType<SettingsPair>().Where(p => p.IsVisible)
                    .Where(p => p.Editor.RenderSize.Width > p.ActualWidth + 1 || p.Children[0].RenderSize.Width < 1)
                    .Select(p => ((Border)p.Parent).Tag).ToList();
                Check($"lebar minimum, {SettingsWindow.SectionTitles[i]}", clipped.Count == 0, string.Join(", ", clipped));
                if (only.Length > 0 && Wanted($"sempit-{i:00}"))
                {
                    await Task.Delay(250);
                    Save(settings, $"sempit-{i:00}");
                }
            }

            void CheckEditors()
            {
                var items = Descendants(settings.RowsPanel).ToList();
                var box = items.OfType<ComboBox>().First();
                var opener = (ToggleButton)box.Template.FindName("Opener", box);
                Check($"bidang klik pilihan, {app.Settings.Current.Theme}", opener.ActualWidth >= box.ActualWidth - 1 && opener.ActualHeight >= 30,
                    $"{opener.ActualWidth:F0} × {opener.ActualHeight:F0}");
                var slider = items.OfType<Slider>().First(t => t.Minimum == 40 && t.Maximum == 100);
                slider.Value = 100;
                settings.UpdateLayout();
                var track = (Track)slider.Template.FindName("PART_Track", slider);
                Check($"isian penggeser, {app.Settings.Current.Theme}", track.DecreaseRepeatButton.ActualWidth > slider.ActualWidth * 0.8);
                var offset = items.OfType<Slider>().Single(t => t.Minimum < 0 && t.Maximum == -t.Minimum || t.Minimum == 0 && t.Maximum == 0);
                app.Settings.Update(s => s.NotchOffset = 20);
                Check("geser notch memperbarui nilai posisi", offset.Value == Math.Min(20, offset.Maximum));
                app.Settings.Update(s => s.NotchOffset = 0);
            }

            static IEnumerable<DependencyObject> Descendants(DependencyObject root)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                {
                    var child = VisualTreeHelper.GetChild(root, i);
                    yield return child;
                    foreach (var item in Descendants(child)) yield return item;
                }
            }

            string notes = Path.Combine(folder, "catatan-galat");
            Directory.CreateDirectory(notes);
            int restarts = 0;
            new ErrorLog(notes).Watch(Application.Current, () => restarts++);
            _ = Application.Current.Dispatcher.BeginInvoke((Action)(() => throw new InvalidOperationException("galat contoh")));
            await Task.Delay(300);
            Check("galat dicatat dan aplikasi tetap berjalan", ErrorLog.FileIn(notes) is { } log && File.ReadAllText(log).Contains("galat contoh") && restarts == 0);
            return lines;
        }

        async Task LooksAsync()
        {
            window.Controller.ForceClose();
            app.Timers.Change((s, _) => s.Pomodoro.Reset(app.Timers.Plan));
            app.Settings.Update(s => (s.NotchMinimal, s.ThinOnSplit, s.IdleEyes, s.ShowMusicInBar, s.ShowAiInBar, s.PrayerInBar) = (false, true, true, false, false, false));
            await Look("mata", default);
            if (only.Contains("mata-beban"))
            {
                // Mouse tiruan yang berputar terus adalah keadaan terberat; yang diam seharusnya hampir nol.
                var costs = new List<string>();
                var self = Process.GetCurrentProcess();
                var time = Stopwatch.StartNew();
                foreach (var (name, eyes, moving) in new[] { ("tanpa mata", false, false), ("diam", true, false), ("bergerak", true, true), ("tanpa mata", false, false), ("diam", true, false), ("bergerak", true, true) })
                {
                    app.Settings.Update(s => s.IdleEyes = eyes);
                    window.Idle.Eyes.Mouse = () => moving ? ((int)(700 + 600 * Math.Cos(time.Elapsed.TotalSeconds * 3)), (int)(300 + 250 * Math.Sin(time.Elapsed.TotalSeconds * 2))) : (400, 400);
                    await Task.Delay(1500);
                    self.Refresh();
                    var (cpu, clock) = (self.TotalProcessorTime, Stopwatch.StartNew());
                    await Task.Delay(5000);
                    self.Refresh();
                    costs.Add($"{name}: {(self.TotalProcessorTime - cpu) / clock.Elapsed * 100:0.00}% satu inti");
                }
                window.Idle.Eyes.Mouse = null;
                File.WriteAllLines(Path.Combine(folder, "mata-beban.txt"), costs);
            }
            window.Idle.Eyes.Follows = false;
            foreach (var (name, x, y) in new[] { ("kiri", -0.8, 0.5), ("kanan", 0.85, 0.7) }) { window.Idle.Eyes.Face(x, y); await Task.Delay(60); Save(window, $"bentuk-mata-{name}"); }
            app.Passwords.Set(true);
            await Task.Delay(500);
            Save(window, "bentuk-mata-sandi");
            app.Passwords.Set(false);
            app.Settings.Update(s => s.EyeStyle = EyeStyle.Classic);
            await Task.Delay(400);
            window.Idle.Eyes.Face(0.7, 0.6);
            Save(window, "bentuk-mata-klasik");
            app.Settings.Update(s => (s.EyeStyle, s.Theme) = (EyeStyle.Glow, NotchTheme.Light));
            await Look("mata-terang", default);
            app.Settings.Update(s => s.Theme = NotchTheme.Dark);
            await Look("tipis", new(false, false, true, false));
            app.Settings.Update(s => s.NotchMinimal = true);
            await Look("minimal", default);
            window.Greet(T("Halo"));
            await Task.Delay(1700);
            Save(window, "bentuk-halo");
            await Task.Delay(1800);
            app.Settings.Update(s => (s.NotchMinimal, s.NavOnHover) = (false, true));
            window.Reveal();
            await Task.Delay(700);
            foreach (var (name, change) in new (string, Action<AppSettings>)[]
            {
                ("lembut", s => (s.SurfaceFill, s.SurfaceGrain) = (SurfaceFill.Soft, 40)),
                ("lembut-terang", s => s.Theme = NotchTheme.Light),
                ("penuh", s => (s.Theme, s.SurfaceFill, s.SurfaceGrain, s.NavOnHover) = (NotchTheme.Custom, SurfaceFill.Full, 60, false)),
                ("krem", s => (s.SurfaceFill, s.SurfaceColor, s.SurfaceGrain) = (SurfaceFill.Plain, "#F3E9D8", 0)),
            })
            {
                app.Settings.Update(change);
                await Page(NotchPage.Tasks, name);
                await Page(NotchPage.Home, name);
            }
            if (Wanted("kaca-notch"))
            {
                foreach (var (kind, bright) in new[] { ("gelap", false), ("cerah", true) })
                {
                    Docking.Glass.Sample = SampleData.Wall(bright);
                    app.Settings.Update(s => (s.Theme, s.SurfaceFill, s.SurfaceGrain, s.Backdrop, s.Style, s.CenterSlot) = (NotchTheme.Dark, SurfaceFill.Plain, 0, NotchBackdrop.Glass, bright ? NotchStyle.Floating : NotchStyle.Attached, IdleSlot.Date));
                    foreach (var page in new[] { NotchPage.Today, NotchPage.Home, NotchPage.Music })
                    {
                        window.SelectPage(page);
                        if (!window.Controller.IsPinned) window.Reveal();
                        await Task.Delay(800);
                        Save(window, $"kaca-notch-{kind}-{page}", new ImageBrush(SampleData.Wall(bright)) { Stretch = Stretch.UniformToFill });
                    }
                    window.Controller.ForceClose();
                    await Task.Delay(700);
                    Save(window, $"kaca-notch-{kind}-tutup", new ImageBrush(SampleData.Wall(bright)) { Stretch = Stretch.UniformToFill });
                }
                Docking.Glass.Sample = null;
                app.Settings.Update(s => (s.Backdrop, s.Style, s.CenterSlot) = (NotchBackdrop.Plain, NotchStyle.Attached, IdleSlot.Empty));
            }
            app.Settings.Update(s => (s.Theme, s.SurfaceFill, s.SurfaceGrain, s.IdleEyes, s.ThinOnSplit) = (NotchTheme.Dark, SurfaceFill.Plain, 0, false, false));

            async Task Look(string name, NotchScene scene)
            {
                window.Scene = scene;
                app.Settings.Update(_ => { });
                await Task.Delay(600);
                Save(window, $"bentuk-{name}");
            }
        }

        async Task DeskAsync()
        {
            if (Wanted("siaga"))
            {
                var standby = new StandbyWindow(app, new(-4000, 0, 1920, 1200), true) { ShowActivated = false };
                standby.Show();
                await Task.Delay(1300);
                Save(standby, "siaga");
                standby.Close();
            }
            foreach (string file in SampleData.Files(app))
            {
                string name = "lihat-" + Path.GetFileName(file).Replace('.', '-');
                if (!Wanted(name)) continue;
                var preview = new PreviewWindow(app, true) { Fixed = (-9000, 0) };
                await preview.ShowAsync(file);
                await Task.Delay(900);
                Save(preview, name);
                preview.Close();
            }
        }

        async Task WidgetsAsync()
        {
            if (!Wanted("widget")) return;
            SampleData.Widgets(app);
            var all = Enum.GetValues<WidgetKind>().SelectMany(k => WidgetGrid.Sizes(k).Select(size => SampleData.Widget(app, k, size))).ToList();
            all.AddRange(all.Where(w => WidgetGrid.TakesColor(w.Kind) && w.Size != WidgetSize.Large).Select((w, i) => w with { Color = AppSettings.CardColors[1 + i % 6] }).ToList());
            for (int part = 0; part * 11 < all.Count; part++)
            {
                var panel = new System.Windows.Controls.WrapPanel { Width = 1440, Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Top };
                foreach (var widget in all.Skip(part * 11).Take(11))
                {
                    var (width, height) = WidgetGrid.Size(widget.Size);
                    var card = new Widgets.WidgetCard(app) { Width = width, Height = height, Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Top };
                    card.Show(widget);
                    panel.Children.Add(card);
                }
                var sheet = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Left = -9000, Top = 0, Width = 1464, SizeToContent = SizeToContent.Height, Content = panel, ResizeMode = ResizeMode.NoResize, Background = new LinearGradientBrush(Color.FromRgb(0x6B, 0x84, 0xA3), Color.FromRgb(0x47, 0x5A, 0x78), 60) };
                sheet.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "TextFont");
                sheet.Show();
                await Task.Delay(900);
                foreach (var card in panel.Children.OfType<Widgets.WidgetCard>()) card.View!.Refresh();
                await Task.Delay(500);
                Save(sheet, $"widget-{part + 1}");
                sheet.Close();
            }
        }

        async Task OverlayAsync(BitmapSource image)
        {
            // Hanya gambar contoh; layar pengguna tidak ditangkap.
            Windows.ScreenRect? chosen = null;
            var overlay = new CaptureOverlay(image, new(-4000, 0, 1000, 625), [new(-3900, 100, 400, 300)], r => chosen = r) { ShowActivated = false };
            overlay.Show();
            await Task.Delay(300);
            overlay.MoveTo(new(150, 150));
            await Task.Delay(150);
            Save(overlay, "tangkap-jendela");
            overlay.Begin(new(200, 120));
            overlay.MoveTo(new(520, 330));
            await Task.Delay(150);
            Save(overlay, "tangkap-area");
            overlay.End(new(520, 330));
            File.WriteAllText(Path.Combine(folder, "tangkap.txt"), $"{chosen}");
            overlay.Close();
        }

        TPage Find<TPage>(NotchPage page) where TPage : FrameworkElement
        {
            window.SelectPage(page);
            return window.PageHost.Children.OfType<TPage>().Single();
        }

        bool Wanted(string name) => only.Length == 0 || only.Any(name.Contains);

        async Task Page(NotchPage page, string kind)
        {
            string name = $"hal-{(int)page:00}-{page}-{kind}";
            if (!Wanted(name)) return;
            window.SelectPage(page);
            await Task.Delay(420);
            Save(window, name);
        }

        void Save(Window target, string name, Brush? behind = null)
        {
            if (target is not SettingsWindow && !Wanted(name)) return;
            var dpi = VisualTreeHelper.GetDpi(target);
            int width = (int)(target.ActualWidth * dpi.DpiScaleX), height = (int)(target.ActualHeight * dpi.DpiScaleY);
            // Latar pengganti: tampilan aslinya tembus pandang.
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen())
            {
                var color = target is SettingsWindow or IntroWindow ? (Windows.WindowsTheme.AppsUseLight() ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20)) : Color.FromRgb(0x5A, 0x82, 0xAA);
                dc.DrawRectangle(behind ?? new SolidColorBrush(color), null, new Rect(0, 0, target.ActualWidth, target.ActualHeight));
            }
            var image = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            image.Render(back);
            image.Render(target);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(stream);
        }
    }

    private static async Task PerformanceAsync(AppServices app, NotchWindow window, string folder, bool full)
    {
        var results = new List<object>();
        foreach (int? fps in full ? [null, 60, 30] : new int?[] { null })
        {
            app.Settings.Update(s => s.Fps = fps);
            results.Add(await MeasureAsync(window, fps));
        }
        double? idle = null;
        var process = Process.GetCurrentProcess();
        if (full)
        {
            app.Settings.Update(s => s.Fps = null);
            await Task.Delay(1000);
            var cpu = process.TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            await Task.Delay(10_000);
            process.Refresh();
            idle = Math.Round((process.TotalProcessorTime - cpu) / clock.Elapsed * 100, 2);
        }
        var resident = process.WorkingSet64 / 1048576;
        var desktop = window.IsOffscreen ? await Docking.DockSamples.MeasureAsync(app) : null;
        File.WriteAllText(Path.Combine(folder, "hasil.json"), JsonSerializer.Serialize(
            new { animasi = results, cpuDiamPersenSatuCore = idle, memoriMB = resident, desktop },
            new JsonSerializerOptions { WriteIndented = true }));
    }

    // Menghitung perubahan nilai animasi, bukan sekadar panggilan render.
    private static async Task<object> MeasureAsync(NotchWindow window, int? requested)
    {
        var gaps = new List<double>();
        var worstPerCycle = new List<double>();
        for (int i = 0; i < 12; i++)
        {
            int start = gaps.Count;
            double last = window.Shape.Progress;
            TimeSpan? lastTime = null;
            var clock = Stopwatch.StartNew();
            void OnFrame()
            {
                double value = window.Shape.Progress;
                if (value == last) return;
                last = value;
                if (lastTime is TimeSpan t) gaps.Add((clock.Elapsed - t).TotalMilliseconds);
                lastTime = clock.Elapsed;
            }
            window.Shape.GeometryChanged += OnFrame;
            window.TogglePin();
            await Task.Delay(550);
            window.Shape.GeometryChanged -= OnFrame;
            worstPerCycle.Add(Math.Round(gaps.Skip(start).DefaultIfEmpty().Max()));
        }
        gaps.Sort();
        return new
        {
            diminta = requested?.ToString() ?? "otomatis",
            target = window.EffectiveFps,
            fpsRataRata = Math.Round(1000 / gaps.Average(), 1),
            jedaP95ms = Math.Round(gaps[(int)(gaps.Count * 0.95)], 1),
            jedaTerburukMs = Math.Round(gaps[^1], 1),
            frame = gaps.Count,
            terburukTiapGerakanMs = worstPerCycle,
        };
    }
}

/// <summary>Isi contoh untuk memeriksa tampilan; tidak pernah dipakai saat aplikasi berjalan biasa.</summary>
internal static class SampleData
{
    public static void Fill(AppServices app)
    {
        app.Stats.Set(new HardwareState(68, 3.9, [new("NVIDIA GeForce RTX 4050 Laptop GPU", true, 42, 61, null, 2.1), new("AMD Radeon 780M Graphics", false, 7, 58, null, 0.4)]) { Fans = [4200, 4500] });
        Ai(app.Ai);
        app.Chat.Set([ChatProvider.Claude, ChatProvider.OpenRouter], [new("claude-fable-5-2", "Claude Fable 5.2"), new("claude-opus-5-6", "Claude Opus 5.6"), new("claude-sonnet-5-6", "Claude Sonnet 5.6"), new("claude-haiku-5-5", "Claude Haiku 5.5")]);
        app.Rates.Set(new(DateTimeOffset.Now, new() { ["USD"] = 1, ["IDR"] = 16250, ["MYR"] = 4.05m, ["EUR"] = 0.86m }));
        app.System.Set(new(0.64f, false, new("a", "Speaker", false)), 70, new(true, "Rumah 5G", true, 4), new(true, false), false);
        app.Notices.Set([
            new(1, "WhatsApp", "", "Rani", "Jadi ketemu jam 7 malam ini?", DateTimeOffset.Now.AddMinutes(-4)),
            new(2, "Outlook", "", "Undangan: Tinjauan desain", "Hari ini pukul 13.30 di ruang Melati", DateTimeOffset.Now.AddMinutes(-2)),
        ]);
        app.Settings.Update(s => s.WindowsNotifications = true);
        app.Settings.Update(s => s.QuietMode = true); // hanya dicatat, tidak dimunculkan
        app.Alerts.Show(new(T("Waktunya minum"), "1.250 / 2.000 ml", "\uEB42"));
        app.Alerts.Show(new(T("Timer selesai"), T("{0} sudah berlalu.", "10 menit"), "\uE916") { Persistent = true });
        app.Settings.Update(s => s.QuietMode = false);
        var now = DateTimeOffset.Now;
        Daily(app);
        app.Shelf.History.Add("https://contoh.id/dokumen/rencana-proyek", now.AddMinutes(-42));
        app.Shelf.History.Add("Halo tim, rapat besok dipindah ke pukul 10.00 di ruang Melati. Tolong bawa catatan minggu lalu ya.", now.AddMinutes(-9));
        app.Shelf.History.Add("SELECT nama, total FROM pesanan WHERE status = 'lunas'", now);
        app.Shelf.History.TogglePin(app.Shelf.History.Items[^1].Id);
        if (Images.Decode(Cover(), 1600) is { } picture) _ = AddPicture();

        async Task AddPicture() { if (await ClipPicture.MakeAsync(picture) is { } image) app.Shelf.History.Add(image, now.AddMinutes(-1)); }
        app.Shelf.AddFiles([Environment.GetFolderPath(Environment.SpecialFolder.Windows), Path.Combine(Environment.SystemDirectory, "notepad.exe"), Path.Combine(Environment.SystemDirectory, "drivers\\etc\\hosts")]);
        app.Media.Set(new MediaInfo("Spotify.exe", "Lagu Contoh yang Judulnya Cukup Panjang", "Penyanyi Contoh", "Album Contoh")
        {
            IsPlaying = true, CanSeek = true, CanNext = true, CanPrevious = true,
            Duration = TimeSpan.FromSeconds(245), Position = TimeSpan.FromSeconds(83), PositionAt = DateTimeOffset.Now,
        }, Cover());
        app.Media.ShowLyrics(Lyrics, LyricsState.Found);
    }

    public static Core.Media.Lyrics? Lyrics => Core.Media.Lyrics.FromLrc("[01:10.00]Baris lirik sebelumnya\n[01:20.00]Ini baris yang sedang dinyanyikan\n[02:50.00]Lalu ini baris berikutnya");

    /// <summary>Lagu karangan sendiri dengan baris pendek, panjang, jeda musik, dan huruf Arab.</summary>
    public static Core.Media.Lyrics? Song => Core.Media.Lyrics.FromLrc("[01:14.00]Lampu kota menyala satu per satu\n[01:20.00]Dan kereta terakhir masih menunggu di peron\n[01:26.00]Kita pulang\n[01:31.00]Lewat jalan kecil di belakang pasar yang selalu wangi roti sampai pagi\n[01:38.00]\n[01:46.00]مدينة صغيرة تنام على صوت المطر\n[01:52.00]Selamat malam");

    private static void Daily(AppServices app)
    {
        var now = DateTime.Now;
        // Isinya selalu bahasa Indonesia, apa pun bahasa tampilannya.
        var read = new QuickGrammar(QuickWords.For("id"), "id", CultureInfo.GetCultureInfo("id-ID"));
        app.Tasks.Change((b, _) =>
        {
            b.Add(new("Kirim proposal ke klien", null, now.AddHours(-3)), now);
            b.Add(read.Task("rapat tim 23.55", now), now);
            b.Add(read.Task("bayar listrik besok", now), now);
            b.Add(read.Task("buang sampah setiap senin dan kamis jam 6 pagi", now), now);
            b.Add(read.Task("servis motor sabtu 09.00-11.00", now), now);
            b.Add(new("Cari ide kado"), now);
            b.SetDone(b.Add(new("Balas email Rani"), now), true, now);
        });
        app.Notes.Change((b, t) => b.Add("Belanja mingguan\n\nBeras 5 kg\nTelur\nSusu dan roti\nSabun cuci piring\n\nCek harga minyak dulu sebelum ke pasar.", t.AddDays(-1)));
        app.Notes.Change((b, t) => b.Add("Ide konten: rekam cara merapikan meja kerja", t.AddDays(-9)));
        app.Notes.Change((b, t) => b.Add("Nomor ruang rapat\nMelati 021, Kenanga 034", t));
        string file = Path.Combine(app.Folder, "contoh.ics");
        string Event(string title, DateTime start, double hours, string extra = "") =>
            $"BEGIN:VEVENT\r\nUID:{title}\r\nDTSTART:{start:yyyyMMddTHHmmss}\r\nDTEND:{start.AddHours(hours):yyyyMMddTHHmmss}\r\nSUMMARY:{title}\r\n{extra}END:VEVENT\r\n";
        var day = now.Date;
        File.WriteAllText(file, "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//contoh//ID\r\nX-WR-CALNAME:Kerja\r\n"
            + Event("Rapat mingguan", day.AddDays(-14).AddHours(9), 1, "LOCATION:Ruang Melati\r\nRRULE:FREQ=WEEKLY\r\n")
            + Event("Tinjauan desain", day.AddHours(13.5), 1.5) + Event("Makan siang klien", day.AddDays(2).AddHours(12), 1) + "END:VCALENDAR\r\n");
        app.Calendar.Import(file);
        File.WriteAllText(file, "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//contoh//ID\r\nX-WR-CALNAME:Keluarga\r\n"
            + Event("Futsal", day.AddDays(-3).AddHours(19), 2, "RRULE:FREQ=WEEKLY\r\n") + Event("Ulang tahun Ibu", day.AddDays(1).AddHours(18), 3)
            + $"BEGIN:VEVENT\r\nUID:libur\r\nDTSTART;VALUE=DATE:{day.AddDays(1):yyyyMMdd}\r\nDTEND;VALUE=DATE:{day.AddDays(3):yyyyMMdd}\r\nSUMMARY:Libur bersama\r\nEND:VEVENT\r\n" + "END:VCALENDAR\r\n");
        app.Calendar.Import(file);
        app.Data.Run("DELETE FROM water");
        int[] past = [1500, 2250, 1250, 2000, 750, 1750];
        for (int i = 0; i < past.Length; i++) app.Data.Insert("INSERT INTO water(at, ml) VALUES($at, $ml)", ("$at", now.AddDays(i - past.Length)), ("$ml", past[i]));
        app.Water.Add(1000);
        app.Water.Add(250);
        app.Reminders.Change((b, t) =>
        {
            b.Items.Clear();
            b.Add(new("Berdiri dan regangkan badan", 30, null), t);
            b.Add(new("Minum vitamin", 0, new TimeOnly(7, 0)), t);
            b.Add(new("Cek pesan masuk", 120, null), t);
            b.Add(read.Reminder("senam setiap jumat jam 6")!, t);
            b.Change(3, r => r with { Enabled = false });
        });
        app.Data.Run("DELETE FROM money");
        app.Money.Change(b => { foreach (string text in new[] { "+7,5jt gaji", "sewa kos 1,8jt", "belanja bulanan 640rb", "bensin 85rb", "makan siang 32.000", "kopi 25rb", "obat 48rb", "bioskop 100rb", "kado 150rb" }) b.Add(read.Money(text)!, now); });
        app.Settings.Update(s => s.Place = new("Jakarta", -6.1754, 106.8272, "Asia/Jakarta", 8, "Indonesia"));
        var hour = now.Date.AddHours(now.Hour);
        Sky[] skies = [Sky.PartlyCloudy, Sky.Cloudy, Sky.Drizzle, Sky.Rain, Sky.Storm, Sky.Fog, Sky.Clear, Sky.Snow];
        app.Weather.Set(new(DateTimeOffset.Now, "Jakarta", 28.4, 32.1, 84, 9, Sky.PartlyCloudy, true,
            [.. Enumerable.Range(0, 24).Select(i => new HourForecast(hour.AddHours(i), 28 - i % 5, skies[i % 8], i % 2 == 0, i * 13 % 90))],
            [.. Enumerable.Range(0, 7).Select(i => new DayForecast(now.Date.AddDays(i), 32 - i % 3, 24 - i % 2, skies[(i + 1) % 8], i * 17 % 95, now.Date.AddHours(5.6), now.Date.AddHours(18.1)))], 25200));
    }

    public const string Script = """
        Selamat pagi semuanya. Terima kasih sudah bergabung.

        Hari ini saya akan menunjukkan tiga hal: apa yang sudah selesai pekan ini, apa yang masih kami kerjakan, dan bantuan apa yang kami butuhkan dari tim lain.

        Kita mulai dari yang sudah selesai. Halaman pembayaran yang baru sudah dipakai semua pelanggan sejak hari Senin, dan waktu tunggunya turun dari empat detik menjadi satu detik.
        """;

    /// <summary>Gambar buatan pengganti kamera: benda jingga di atas meja.</summary>
    public static Lekuk.Windows.CameraFrame Camera()
    {
        const int width = 640, height = 426;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xCF, 0xD6, 0xDC), Color.FromRgb(0x8C, 0x96, 0xA0), 90), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x7A, 0x5A, 0x40)), null, new Rect(0, 300, width, 126));
            dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(0xFF, 0x9A, 0x2E), Color.FromRgb(0xD9, 0x68, 0x0C)), null, new Point(320, 220), 120, 116);
        }
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        return new(width, height, Images.Pixels(image));
    }

    /// <summary>Pemandangan buatan pengganti wallpaper.</summary>
    public static BitmapSource Wall(bool bright)
    {
        const int width = 1536, height = 960;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var (top, low, sun, hill) = bright ? (Color.FromRgb(0x9F, 0xD8, 0xFF), Color.FromRgb(0xFF, 0xF1, 0xD6), Colors.White, Color.FromRgb(0x5F, 0xA8, 0x6E)) : (Color.FromRgb(0x2A, 0x1B, 0x5E), Color.FromRgb(0xE0, 0x5A, 0x8C), Color.FromRgb(0xFF, 0xB3, 0x5C), Color.FromRgb(0x1D, 0x24, 0x4A));
            dc.DrawRectangle(new LinearGradientBrush(top, low, 90), null, new Rect(0, 0, width, height));
            dc.DrawEllipse(new SolidColorBrush(sun), null, new Point(930, 210), 130, 130);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x35, 0x9D, 0xE8)), null, new Point(470, 120), 150, 90);
            dc.DrawEllipse(new SolidColorBrush(hill), null, new Point(500, 1000), 900, 380);
        }
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        image.Freeze();
        return image;
    }

    public static string[] Files(AppServices app)
    {
        string folder = Path.GetFullPath(Path.Combine(app.Folder, "contoh"));
        Directory.CreateDirectory(folder);
        string At(string name) => Path.Combine(folder, name);
        File.WriteAllText(At("catatan.txt"), Script + "\n\n" + Script);
        File.WriteAllText(At("baca.md"), "# Lekuk\n\nNotch interaktif untuk **Windows**.\n\n## Menjalankan\n\n```powershell\ndotnet run --project src/Lekuk.App\n```\n\n- Halaman bisa diurutkan\n- Widget di desktop\n\nLihat [dokumentasi](https://contoh.id).");
        File.WriteAllText(At("kode.cs"), string.Join('\n', Enumerable.Range(1, 40).Select(i => i % 8 == 0 ? "" : $"    var nilai{i} = Hitung({i}, \"baris contoh nomor {i}\"); // keterangan singkat")));
        File.WriteAllBytes(At("foto.png"), Cover());
        File.WriteAllBytes(At("nada.wav"), Tones.Create(AlertSound.Rise, 0));
        File.WriteAllBytes(At("data.bin"), [0, 1, 2, 3, 0, 9]);
        File.Delete(At("arsip.zip"));
        using (var zip = System.IO.Compression.ZipFile.Open(At("arsip.zip"), System.IO.Compression.ZipArchiveMode.Create))
            foreach (string name in new[] { "catatan.txt", "baca.md", "kode.cs" }) { using var entry = new StreamWriter(zip.CreateEntry("proyek/" + name).Open()); entry.Write(File.ReadAllText(At(name))); }
        // PDF terkecil yang sah: dua halaman dengan satu baris teks.
        string[] objects =
        [
            "<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 2/Kids[3 0 R 4 0 R]>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 5 0 R/Resources<</Font<</F 6 0 R>>>>>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 5 0 R/Resources<</Font<</F 6 0 R>>>>>>", "<</Length 58>>stream\nBT /F 30 Tf 70 740 Td (Laporan contoh, satu baris.) Tj ET     \nendstream", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
        ];
        var pdf = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++) { offsets.Add(pdf.Length); pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
        int start = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n{string.Concat(offsets.Select(o => $"{o:0000000000} 00000 n \n"))}trailer<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{start}\n%%EOF");
        File.WriteAllText(At("laporan.pdf"), pdf.ToString(), System.Text.Encoding.Latin1);
        return [.. Directory.GetFiles(folder), folder];
    }

    public static void Widgets(AppServices app)
    {
        var now = DateTime.Now;
        // Turun sejak pagi, sempat diisi, lalu ada jeda saat komputer mati.
        app.Battery.Set([.. Enumerable.Range(0, 138).Where(i => i is < 40 or > 78).Select(i => new PowerPoint(now.AddMinutes((i - 138) * 10), i < 40 ? 92 - i : i < 100 ? 45 + (i - 78) * 2 : 89 - (i - 100) / 2, i is > 78 and < 100))]);
        app.Stats.Set((3.4e6, 212e3));
        string folder = Path.Combine(app.Folder, "foto");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "contoh.png"), Cover());
    }

    public static Widget Widget(AppServices app, WidgetKind kind, WidgetSize size)
    {
        var widget = new Widget("contoh", kind, size, 0, 0);
        return kind switch
        {
            WidgetKind.Note => widget with { Note = app.Notes.Book.Items.First(n => n.Title.StartsWith("Belanja")).Id },
            WidgetKind.Gallery => widget with { Folder = Path.Combine(app.Folder, "foto") },
            _ => widget,
        };
    }

    public static void Chat(AppServices app, bool answered)
    {
        var talk = app.Chat.Talk;
        talk.Clear();
        talk.Ask("Bagaimana cara membaca berkas teks baris demi baris di C#? Jelaskan singkat.", "Claude Opus 5.6");
        if (answered)
        {
            talk.Append("""
                Pakai **`File.ReadLines`**. Berkas dibaca bertahap, jadi memori tetap hemat walau isinya besar.

                ```csharp
                foreach (string baris in File.ReadLines("catatan.txt"))
                    Console.WriteLine(baris);
                ```

                Pilihan lain:

                - `ReadAllLines` memuat semuanya sekaligus, cocok untuk berkas kecil.
                - `ReadLinesAsync` tidak menahan tampilan aplikasi.
                1. Rinciannya ada di [dokumentasi .NET](https://learn.microsoft.com/dotnet).
                """);
            talk.Finish();
        }
        app.Chat.Use(ChatProvider.Claude); // memberi tahu halamannya
    }

    private static void Ai(AiMonitor ai)
    {
        Send("Situs Contoh", "UserPromptSubmit");
        Send("Situs Contoh", "Stop");
        Send("API Contoh", "UserPromptSubmit");
        for (int i = 1; i <= 7; i++) Send("API Contoh", "TaskCreated", task: $"{i}");
        for (int i = 1; i <= 3; i++) Send("API Contoh", "TaskCompleted", task: $"{i}");
        Send("API Contoh", "PreToolUse", "Edit");
        void Send(string id, string name, string? tool = null, string? task = null) =>
            ai.Apply(new(name, id) { Project = id, Tool = tool, TaskId = task });
    }

    internal static byte[] Cover()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xE8, 0x6A, 0x4A), Color.FromRgb(0x2D, 0x3A, 0x8C), 60), null, new Rect(0, 0, 300, 300));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xF7, 0xD9, 0x8B)), null, new Point(190, 120), 62, 62);
        }
        var image = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
