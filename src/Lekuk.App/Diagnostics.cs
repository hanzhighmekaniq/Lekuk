using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Chat;
using Lekuk.Core.Control;
using Lekuk.Core.Daily;
using Lekuk.Core.Media;

namespace Lekuk.App;

/// <summary>Pengukuran nyata dan gambar tampilan dengan data contoh.</summary>
public static class Diagnostics
{
    public static async Task RunAsync(string folder, string mode)
    {
        int exitCode = 0;
        try
        {
            Directory.CreateDirectory(folder);
            var app = App.CreateServices(folder);
            app.Settings.Update(s => s.LyricsOnline = false); // data contoh tidak boleh memicu jaringan
            var window = new NotchWindow(app);
            window.Show();
            app.StartClock();
            await Task.Delay(1200);
            if (mode == "--snapshot") await SnapshotAsync(app, window, folder);
            else await PerformanceAsync(app, window, folder, mode == "--measure");
        }
        catch (Exception ex)
        {
            exitCode = 1;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "galat.txt"), ex.ToString());
        }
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
        app.Settings.Update(s => (s.PrayerStyle, s.WaterStyle) = (PrayerStyle.Ring, WaterStyle.Classic));
        await Page(NotchPage.Prayer, "cincin");
        app.Settings.Update(s => (s.CalendarWeekView, s.ControlSize) = (true, ControlSize.Small));
        await Page(NotchPage.Control, "kecil");
        app.Settings.Update(s => s.ControlSize = ControlSize.Large);
        await Page(NotchPage.Control, "besar");
        window.SelectPage(NotchPage.Control);
        window.PageHost.Children.OfType<Pages.ControlPage>().Single().ShowPower(true);
        await Page(NotchPage.Control, "daya");
        await app.Search.PrepareAsync();
        window.SelectPage(NotchPage.Search);
        foreach (var (text, kind) in new[] { ("kal", "hasil"), ("15% dari 80rb", "hitung") })
        {
            window.PageHost.Children.OfType<Pages.SearchPage>().Single().Search(text);
            await Task.Delay(700);
            await Page(NotchPage.Search, kind);
        }
        var chat = (Pages.ChatPage)window.PageHost.Children.OfType<Pages.ChatPage>().Single();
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
        app.Hud.Show(HudService.Volume(app.System.Audio));
        await Page(NotchPage.System, "indikator");
        await Page(NotchPage.Calendar, "pekan");
        await Page(NotchPage.Water, "klasik");
        app.Settings.Update(s => (s.HomeWide, s.Shortcuts) = (true, [.. s.Shortcuts, new("Notepad", Path.Combine(Environment.SystemDirectory, "notepad.exe"))]));
        await Page(NotchPage.Home, "lebar");

        app.Timers.Change((s, t) => { s.Pomodoro.Phase = Core.Time.PomodoroPhase.Focus; s.Pomodoro.FocusDone = 2; s.Pomodoro.Clock.Start(t); s.Pomodoro.Clock.EndsAt = t.AddMinutes(16.4); });
        foreach (var (tab, kind) in new[] { ("PomodoroTab", "pomodoro"), ("StopwatchTab", "stopwatch") })
        {
            window.SelectPage(NotchPage.Timer);
            app.Timers.Change((s, t) => { if (kind == "stopwatch") { s.Stopwatch.Before = TimeSpan.FromSeconds(95.4); s.Stopwatch.Laps = [TimeSpan.FromSeconds(31.2), TimeSpan.FromSeconds(64.8)]; } });
            ((System.Windows.Controls.RadioButton)((FrameworkElement)window.PageHost.Children.OfType<Pages.TimerPage>().Single()).FindName(tab)).IsChecked = true;
            await Page(NotchPage.Timer, kind);
        }
        app.Settings.Update(s => (s.PomodoroStyle, s.ShelfStyle, s.AlertVolume) = (PomodoroStyle.Wheel, ShelfStyle.Classic, 0));
        ((System.Windows.Controls.RadioButton)((FrameworkElement)window.PageHost.Children.OfType<Pages.TimerPage>().Single()).FindName("PomodoroTab")).IsChecked = true;
        await Page(NotchPage.Timer, "roda");
        await Page(NotchPage.Shelf, "klasik");

        typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window.MoreButton, null);
        await Task.Delay(420);
        Save(window, "hal-99-semua");
        window.SelectPage(NotchPage.Home);
        app.Alerts.Show(new(T("Sesi fokus selesai"), T("Jeda {0} menit.", 5), "\uE916") { Actions = [new(T("Mulai"), () => { }), new(T("Nanti"), () => { })] });
        await Task.Delay(500);
        Save(window, "pesan-kartu");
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

        app.Settings.Update(s => s.FloatingLyrics = true);
        var lyrics = new FloatingLyrics(app);
        lyrics.Update();
        await Task.Delay(300);
        Save(lyrics, "lirik-melayang");
        lyrics.Close();

        var settings = new SettingsWindow(app) { ShowActivated = false };
        settings.Show();
        for (int i = 0; i < settings.SectionCount; i++)
        {
            if (!Wanted($"atur-{i:00}-{SettingsWindow.SectionTitles[i]}")) continue;
            settings.Select(i);
            await Task.Delay(250);
            Save(settings, $"atur-{i:00}");
        }
        settings.Close();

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

        bool Wanted(string name) => only.Length == 0 || only.Any(name.Contains);

        async Task Page(NotchPage page, string kind)
        {
            string name = $"hal-{(int)page:00}-{page}-{kind}";
            if (!Wanted(name)) return;
            window.SelectPage(page);
            await Task.Delay(420);
            Save(window, name);
        }

        void Save(Window target, string name)
        {
            if (target is not SettingsWindow && !Wanted(name)) return;
            var dpi = VisualTreeHelper.GetDpi(target);
            int width = (int)(target.ActualWidth * dpi.DpiScaleX), height = (int)(target.ActualHeight * dpi.DpiScaleY);
            // Latar pengganti: tampilan aslinya tembus pandang.
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen())
            {
                var color = target is SettingsWindow ? (Windows.WindowsTheme.AppsUseLight() ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20)) : Color.FromRgb(0x5A, 0x82, 0xAA);
                dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, target.ActualWidth, target.ActualHeight));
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
        File.WriteAllText(Path.Combine(folder, "hasil.json"), JsonSerializer.Serialize(
            new { animasi = results, cpuDiamPersenSatuCore = idle, memoriMB = process.WorkingSet64 / 1048576 },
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
        Ai(app.Ai);
        app.Chat.Set([ChatProvider.Claude, ChatProvider.OpenRouter], [new("claude-fable-5-2", "Claude Fable 5.2"), new("claude-opus-5-6", "Claude Opus 5.6"), new("claude-sonnet-5-6", "Claude Sonnet 5.6"), new("claude-haiku-5-5", "Claude Haiku 5.5")]);
        app.System.Set(new(0.64f, false, new("a", "Speaker", false)), 70, new(true, "Rumah 5G", true, 4), new(true, false), false);
        app.Notices.Set([
            new(1, "WhatsApp", "", "Rani", "Jadi ketemu jam 7 malam ini?", DateTimeOffset.Now.AddMinutes(-4)),
            new(2, "Outlook", "", "Undangan: Tinjauan desain", "Hari ini pukul 13.30 di ruang Melati", DateTimeOffset.Now.AddMinutes(-2)),
        ]);
        app.Settings.Update(s => s.WindowsNotifications = true);
        app.Settings.Update(s => s.QuietMode = true); // hanya dicatat, tidak dimunculkan
        app.Alerts.Show(new(T("Waktunya minum"), "1.250 / 2.000 ml", "\uEB42"));
        app.Settings.Update(s => s.QuietMode = false);
        var now = DateTimeOffset.Now;
        Daily(app);
        app.Shelf.History.Add("https://contoh.id/dokumen/rencana-proyek", now.AddMinutes(-42));
        app.Shelf.History.Add("Halo tim, rapat besok dipindah ke pukul 10.00 di ruang Melati. Tolong bawa catatan minggu lalu ya.", now.AddMinutes(-9));
        app.Shelf.History.Add("SELECT nama, total FROM pesanan WHERE status = 'lunas'", now);
        app.Shelf.History.TogglePin(app.Shelf.History.Items[^1].Id);
        app.Shelf.AddFiles([Environment.GetFolderPath(Environment.SpecialFolder.Windows), Path.Combine(Environment.SystemDirectory, "notepad.exe"), Path.Combine(Environment.SystemDirectory, "drivers\\etc\\hosts")]);
        app.Media.Set(new MediaInfo("Spotify.exe", "Lagu Contoh yang Judulnya Cukup Panjang", "Penyanyi Contoh", "Album Contoh")
        {
            IsPlaying = true, CanSeek = true, CanNext = true, CanPrevious = true,
            Duration = TimeSpan.FromSeconds(245), Position = TimeSpan.FromSeconds(83), PositionAt = DateTimeOffset.Now,
        }, Cover());
        app.Media.ShowLyrics(Lyrics.FromLrc("[01:10.00]Baris lirik sebelumnya\n[01:20.00]Ini baris yang sedang dinyanyikan\n[02:50.00]Lalu ini baris berikutnya"), LyricsState.Found);
    }

    private static void Daily(AppServices app)
    {
        var now = DateTime.Now;
        app.Tasks.Change((b, _) =>
        {
            b.Add(new("Kirim proposal ke klien", null, now.AddHours(-3)), now);
            b.Add(QuickText.Task("rapat tim 23.55", now), now);
            b.Add(QuickText.Task("bayar listrik besok", now), now);
            b.Add(QuickText.Task("servis motor sabtu 09.00-11.00", now), now);
            b.Add(new("Cari ide kado"), now);
            b.SetDone(b.Add(new("Balas email Rani"), now), true, now);
        });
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
            b.Change(3, r => r with { Enabled = false });
        });
        app.Data.Run("DELETE FROM money");
        app.Money.Change(b => { foreach (string text in new[] { "+7,5jt gaji", "sewa kos 1,8jt", "belanja bulanan 640rb", "bensin 85rb", "makan siang 32.000", "kopi 25rb", "obat 48rb", "bioskop 100rb", "kado 150rb" }) b.Add(QuickText.Money(text)!, now); });
        app.Settings.Update(s => s.Place = new("Jakarta", -6.1754, 106.8272, "Asia/Jakarta", 8, "Indonesia"));
        var hour = now.Date.AddHours(now.Hour);
        Sky[] skies = [Sky.PartlyCloudy, Sky.Cloudy, Sky.Drizzle, Sky.Rain, Sky.Storm, Sky.Fog, Sky.Clear, Sky.Snow];
        app.Weather.Set(new(DateTimeOffset.Now, "Jakarta", 28.4, 32.1, 84, 9, Sky.PartlyCloudy, true,
            [.. Enumerable.Range(0, 24).Select(i => new HourForecast(hour.AddHours(i), 28 - i % 5, skies[i % 8], i % 2 == 0, i * 13 % 90))],
            [.. Enumerable.Range(0, 7).Select(i => new DayForecast(now.Date.AddDays(i), 32 - i % 3, 24 - i % 2, skies[(i + 1) % 8], i * 17 % 95, now.Date.AddHours(5.6), now.Date.AddHours(18.1)))], 25200));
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

    private static byte[] Cover()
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
