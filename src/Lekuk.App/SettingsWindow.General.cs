using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Lekuk.App.Docking;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Docking;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private static string Profile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private void BuildGeneral()
    {
        var s = _settings.Current;
        Header("Umum");
        // Instance uji memakai folder data lain dan tidak boleh ikut berjalan saat Windows dimulai.
        var start = new SettingsSwitch { IsChecked = StartsWithWindows, MinWidth = 0, IsEnabled = _app.Folder == AppServices.DefaultFolder };
        start.WhenToggled(on => { if (!SetStartsWithWindows(on)) { Say(T("Windows menolak perubahan ini.")); Build(); } });
        Row("Mulai saat masuk Windows", start, start);
        Toggle("Sapaan saat HanzDeck dimulai", s.Greeting, (x, v) => x.Greeting = v);
        Toggle("Sematkan terbuka saat HanzDeck dimulai", s.KeepOpen, (x, v) => x.KeepOpen = v);

        Header("Bahasa dan waktu");
        Choice("Bahasa", [("Ikuti Windows", AppLanguage.Windows), .. L.Available.Select(l => (l.Name, l.Id))], s.Language, (x, v) => { x.Language = v; Dispatcher.BeginInvoke(Build); });
        if (L.Resolve(s.Language, CultureInfo.CurrentUICulture) != L.Current)
        {
            var restart = new Button { Content = T("Mulai ulang HanzDeck"), Style = (Style)FindResource("PrimaryAction") };
            restart.Click += (_, _) => { _settings.Flush(); _app.Restart("Umum"); };
            Row("Bahasa berganti setelah HanzDeck dimulai ulang", restart, restart);
        }
        Choice("Format jam", [("Ikuti Windows", ClockStyle.Auto), ("24 jam", ClockStyle.Hours24), ("12 jam", ClockStyle.Hours12)], s.Clock, (x, v) => x.Clock = v);

        Header("Susunan siap pakai");
        Note("Mengubah beberapa pengaturan sekaligus. Data, lokasi, widget, dan aplikasi yang tersemat tidak berubah.");
        foreach (var preset in SettingsPreset.All) PresetRow(preset);

        Header("Bagikan setelan lewat kode");
        Action("Salin kode setelan ini", "Salin kode", () => Say(T(_app.Shelf.Copy(LayoutCode.Write(_settings.Current)) ? "Kode disalin. Tempel di obrolan untuk dikirim." : "Clipboard sedang dipakai aplikasi lain. Coba lagi.")));
        Action("Pakai kode dari teman", "Tempel kode", () => _ = UseCodeAsync(_app.Shelf.ReadText()));
        Note("Kirim kodenya lewat obrolan, lalu teman Anda menempelnya di sini. Wallpaper, lokasi, kalender, catatan, API key, dan berkas pribadi tidak ikut.");

        Header("Putaran kipas");
        if (!SensorService.IsOffered) Note("Belum didukung di komputer ini. Untuk sekarang, putaran kipas hanya bisa dibaca di sebagian laptop Lenovo, Acer, dan ASUS.");
        else
        {
            var fans = new SettingsSwitch { IsChecked = SensorService.IsInstalled, MinWidth = 0, IsEnabled = _app.Folder == AppServices.DefaultFolder };
            fans.WhenToggled(on => _ = SetFansAsync(fans, on));
            Row("Baca putaran kipas (RPM)", fans, fans);
            Note("Laptop hanya membuka putaran kipas untuk administrator, jadi HanzDeck memasang pembaca kecil terpisah. Pembaca ini hanya membaca, dan Windows meminta izin sekali saja.");
        }

        Header("Pindahkan tata letak");
        Action("Simpan tata letak ini ke berkas", "Ekspor", Export);
        Action("Pakai tata letak dari berkas", "Impor", Import);
        Note("Berkasnya tidak memuat kalender, lokasi, catatan, API key, atau data pribadi lain.");
        BuildBackup();

        Header("Pengenalan");
        Action("Pilihan awal, langkah demi langkah", "Ulangi", () => _app.ShowIntro());
        Action("Tur singkat di notch", "Mulai", () => { Close(); _app.ShowTour(); });
    }

    private void BuildBackup()
    {
        var backup = _app.Backup;
        Header("Cadangan data");
        Toggle("Cadangkan otomatis setiap hari", _settings.Current.BackupOn, (x, v) => x.BackupOn = v);

        var now = new Button { Content = T("Cadangkan") };
        now.Click += async (_, _) => Say(await backup.CreateAsync() ? T("Cadangan dibuat.") : T("Cadangan belum bisa dibuat. {0}", backup.Problem ?? ""));
        var state = Make.Text("", "Dim", 12.5);
        (state.VerticalAlignment, state.Margin) = (VerticalAlignment.Center, new Thickness(0, 0, 12, 0));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { state, now } };
        Row("Cadangkan sekarang", line, now);
        line.Loaded += (_, _) => { backup.Changed += Show; _ = backup.FindLastAsync(); };
        line.Unloaded += (_, _) => backup.Changed -= Show;
        Show();

        var folder = new Button { Content = T("Ganti folder") };
        folder.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = T("Pilih folder cadangan") };
            if (dialog.ShowDialog(this) != true) return;
            _settings.Update(x => x.BackupFolder = dialog.FolderName);
            Build();
        };
        var open = new Button { Content = T("Buka folder"), Margin = new Thickness(0, 0, 8, 0) };
        open.Click += (_, _) => { if (Directory.Exists(backup.Folder)) Shell.Open(backup.Folder); else Say(T("Belum ada cadangan.")); };
        Row("Folder cadangan", new StackPanel { Orientation = Orientation.Horizontal, Children = { open, folder } }, folder, _settings.Current.BackupFolder.Length > 0 ? backup.Folder : null);
        if (_settings.Current.BackupFolder.Length > 0) Action("Simpan lagi di folder bawaan", "Kembalikan", () => { _settings.Update(x => x.BackupFolder = ""); Build(); });

        Action("Pulihkan dari cadangan", "Pilih cadangan", () => _ = RestoreAsync());
        Note("Berisi catatan, tugas, keuangan, pengingat, kalender, dan pengaturan. API key tidak ikut. Empat belas cadangan terakhir disimpan; pilih folder OneDrive atau disk lain supaya tetap aman bila disk ini rusak.");

        void Show()
        {
            now.IsEnabled = !backup.IsBusy;
            state.Text = backup.IsBusy ? T("Sedang mencadangkan") : backup.Last is { } last ? T("Terakhir {0}", $"{TaskText.DayInline(last.At, DateTime.Now)} {TaskText.Clock(last.At)}") : T("Belum ada cadangan");
        }
    }

    private async Task RestoreAsync()
    {
        var dialog = new OpenFileDialog { Title = T("Pilih cadangan"), Filter = "ZIP|*.zip" };
        if (Directory.Exists(_app.Backup.Folder)) dialog.InitialDirectory = _app.Backup.Folder;
        if (dialog.ShowDialog(this) != true) return;
        if (Direction.Ask(this, T("Semua catatan, tugas, keuangan, dan pengaturan diganti dengan isi cadangan ini, lalu HanzDeck dimulai ulang. Data sekarang dicadangkan dulu. Lanjutkan?"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await _app.Backup.RestoreAsync(dialog.FileName) is { } problem) Say(problem);
    }

    private async Task SetFansAsync(SettingsSwitch fans, bool on)
    {
        fans.IsEnabled = false;
        Say(await FanSetup.SetAsync(on));
        Build();
    }

    private static string StartCommand => $"\"{Environment.ProcessPath}\" {Program.StartedByWindows}";
    public static bool StartsWithWindows => Startup.IsOn("Lekuk", Environment.ProcessPath!);
    /// <summary>Sebelum bernama HanzDeck, programnya bernama Lekuk.exe.</summary>
    public static void KeepStartsWithWindows() => Startup.Move("Lekuk", "Lekuk.exe", StartCommand);
    public static bool SetStartsWithWindows(bool on) => Startup.Set("Lekuk", StartCommand, on);

    private void PresetRow(SettingsPreset preset)
    {
        var use = new Button { Content = T("Pakai") };
        use.Click += (_, _) =>
        {
            var before = _settings.Current.Clone();
            _settings.Update(preset.Apply);
            Build();
            Offer(T("Susunan {0} dipakai.", T(preset.Name)), before);
        };
        var (glyph, tint) = preset.Name switch
        {
            "Mirip macOS" => ("\uE7F4", "#407BE6"),
            "Minimalis" => ("\uE916", "#596579"),
            "Produktif" => ("\uE9D5", "#168870"),
            "Ibadah" => ("\uE823", "#8355BC"),
            _ => ("\uEC0A", "#CA662F"),
        };
        Row(preset.Name, use, use, preset.Note, Tile(glyph, tint, 32));
        AutomationProperties.SetName(use, T("Pakai susunan {0}", T(preset.Name)));
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { Title = T("Simpan tata letak"), FileName = T("Tata letak HanzDeck") + ".json", Filter = "JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, LayoutFile.Write(_settings.Current, Profile));
            Say(T("Tata letak disimpan."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Say(T("Berkasnya tidak bisa ditulis. Pilih folder lain.")); }
    }

    private void Import()
    {
        var dialog = new OpenFileDialog { Title = T("Pilih berkas tata letak"), Filter = "JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        AppSettings? next = null;
        try { if (new FileInfo(dialog.FileName).Length < 4_000_000) next = LayoutFile.Read(File.ReadAllText(dialog.FileName), _settings.Current, Profile, Path.Exists); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (next is null) { Say(T("Ini bukan berkas tata letak HanzDeck. Tidak ada yang diubah.")); return; }
        var before = _settings.Current.Clone();
        _settings.Replace(next);
        Build();
        Offer(T("Tata letak dipakai. Aplikasi yang tidak ada di komputer ini dilewati."), before);
    }

    /// <param name="text">Pesan yang memuat kodenya; boleh ada kalimat lain di sekitarnya.</param>
    internal async Task UseCodeAsync(string? text)
    {
        var apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        DockItem[] taskbar = [];
        try
        {
            foreach (var app in await _app.Apps.GetAsync()) apps.TryAdd(app.Target, app.Name);
            // Dock yang belum pernah dinyalakan akan berisi aplikasi dari taskbar; itu juga dihitung milik penerima.
            if (!_settings.Current.DockSeeded) taskbar = await DockHost.TaskbarAsync(_app);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException or IOException or UnauthorizedAccessException) { } // aplikasinya dilewati, tampilannya tetap bisa dipakai

        var before = _settings.Current.Clone();
        var mine = before.Clone();
        if (taskbar.Length > 0) mine.DockItems = [.. taskbar.Where(t => mine.DockItems.All(i => !i.Target.Equals(t.Target, StringComparison.OrdinalIgnoreCase))), .. mine.DockItems];
        switch (LayoutCode.Read(text, mine, apps, out var next))
        {
            case LayoutCodeProblem.Missing: Say(T("Tidak ada kode setelan di clipboard. Salin pesannya dulu, lalu coba lagi.")); return;
            case LayoutCodeProblem.Broken: Say(T("Kodenya tidak utuh. Minta dikirim ulang, lalu salin seluruhnya.")); return;
            case LayoutCodeProblem.Newer: Say(T("Kode ini dibuat versi HanzDeck yang lebih baru. Perbarui dulu aplikasinya.")); return;
        }
        _settings.Replace(next!);
        Build();
        Offer(T("Setelan dari kode dipakai. Aplikasi yang tidak ada di komputer ini dilewati."), before);
    }

    private void BuildAbout()
    {
        Header("Tentang");
        var update = new Button();
        ShowUpdate();
        update.Loaded += (_, _) => _app.Updates.Changed += ShowUpdate;
        update.Unloaded += (_, _) => _app.Updates.Changed -= ShowUpdate;
        update.Click += async (_, _) =>
        {
            if (_app.Updates.Found is not null) { await _app.Updates.InstallAsync(); return; }
            await _app.Updates.CheckAsync();
            if (_app.Updates.Found is { } found) Say(T("HanzDeck {0} tersedia", found.Version));
            if (_app.Updates.State == UpdateState.Current) Say(T("HanzDeck sudah versi terbaru."));
            if (_app.Updates.State == UpdateState.Failed) Say(T("Tidak bisa mengecek sekarang. Periksa internet Anda."));
        };
        Row(T("HanzDeck {0}", UpdateService.Version), update, update);
        Toggle("Beri tahu bila ada versi baru", _settings.Current.UpdateCheck, (x, v) => x.UpdateCheck = v);
        Action("Pengaturan, tugas, dan catatan tersimpan di folder ini", "Buka folder", () => Shell.Open(_app.Folder));
        if (ErrorLog.FileIn(_app.Folder) is { } errors) Action("Catatan galat, hanya tersimpan di komputer ini", "Buka", () => Shell.Open(errors));
        string licenses = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");
        if (File.Exists(licenses)) Action("Lisensi komponen yang dipakai", "Buka", () => Shell.Open(licenses));

        Header("Yang dikirim ke internet");
        Note("HanzDeck tidak punya server sendiri dan tidak mengumpulkan data pemakaian. Sambungan hanya terjadi untuk fitur berikut.");
        foreach (var (name, note) in new[]
        {
            ("Cuaca", "Koordinat kota yang Anda pilih dikirim ke Open-Meteo, paling sering tiap 30 menit."),
            ("Lirik", "Judul, artis, album, dan durasi lagu dikirim ke lrclib.net. Bisa dimatikan di Musik dan lirik."),
            ("Kalender", "Alamat langganan yang Anda tambahkan dibaca tiap 30 menit."),
            ("Tanya AI", "Pertanyaan dikirim ke penyedia yang Anda pilih, dengan kunci Anda sendiri."),
            ("Terjemahan", "Teksnya dikirim ke penyedia AI yang Anda pilih, dengan kunci Anda sendiri."),
            ("Konversi mata uang", "Kurs harian diambil dari exchangerate-api.com setelah Anda mengetik konversi. Angkanya tidak ikut dikirim."),
            ("Pembaruan", "Sekali sehari versi terbaru ditanyakan ke GitHub. Data Anda tidak ikut dikirim."),
        }) Row(name, new TextBlock(), Rows, note);

        void ShowUpdate()
        {
            var updates = _app.Updates;
            update.Content = T(updates.State switch { UpdateState.Checking => "Sedang mengecek", UpdateState.Downloading => "Sedang mengunduh", _ => updates.Found is null ? "Cek pembaruan" : "Perbarui" });
            if (updates.Percent is { } percent) update.Content = T("Mengunduh {0}%", percent);
            update.IsEnabled = updates.State is not (UpdateState.Checking or UpdateState.Downloading);
        }
    }

    private static readonly (string Name, string Color)[] SurfaceColors =
    [
        ("Biru malam", "#16213A"), ("Arang", "#1E1F24"), ("Hutan", "#12291F"), ("Anggur", "#3A1626"), ("Kopi", "#2B1D14"), ("Ungu tua", "#2A1C4A"), ("Krem", "#F3E9D8"), ("Kabut", "#DDE3EA"),
    ];

    /// <summary>Pilihan warna siap pakai, dengan kolom untuk warna lain.</summary>
    private void ColorRow(string label, string current, Action<AppSettings, string> set)
    {
        var swatches = new WrapPanel { MaxWidth = 356 };
        foreach (var (name, color) in SurfaceColors)
        {
            var chip = new RadioButton { IsChecked = string.Equals(color, current, StringComparison.OrdinalIgnoreCase), Style = null, Margin = new Thickness(0, 0, 2, 0), ToolTip = T(name), Cursor = Cursors.Hand, Template = SwatchTemplate([color, color]) };
            AutomationProperties.SetName(chip, T(name));
            chip.Checked += (_, _) => { _settings.Update(x => set(x, color)); Build(); };
            swatches.Children.Add(chip);
        }
        var box = new TextBox { Text = current, Width = 96, MaxLength = 7, ToolTip = T("Kode warna, misalnya #16213A"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left }.Own();
        AutomationProperties.SetName(box, T("Kode warna"));
        box.LostKeyboardFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        var all = new StackPanel { Children = { swatches, box } };
        Row(label, all, all).Margin = new Thickness(0, 6, 0, 6);

        void Commit()
        {
            string text = box.Text.Trim() is { Length: 6 } bare ? "#" + bare : box.Text.Trim();
            if (!AppSettings.IsHexColor(text)) { box.Text = current; return; }
            if (string.Equals(text, current, StringComparison.OrdinalIgnoreCase)) return;
            current = text.ToUpperInvariant();
            _settings.Update(x => set(x, current));
            Dispatcher.BeginInvoke(Build);
        }
    }
}
