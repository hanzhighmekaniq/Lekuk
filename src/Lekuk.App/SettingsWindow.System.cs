using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lekuk.Core;
using Lekuk.Core.Control;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildHud()
    {
        var s = _settings.Current;
        Header("Indikator");
        Note("Muncul sebentar di notch saat ada perubahan.");
        Toggle("Volume dan senyap", s.HudVolume, (x, v) => x.HudVolume = v);
        Toggle("Ganti indikator volume Windows", s.HudReplaceWindows, (x, v) => x.HudReplaceWindows = v);
        Note("Lekuk menangani tombol volume di keyboard supaya indikator Windows tidak ikut muncul. Berhenti otomatis saat aplikasi layar penuh dipakai.");
        Toggle("Kecerahan layar", s.HudBrightness, (x, v) => x.HudBrightness = v);
        Toggle("Pengisi daya dan baterai lemah", s.HudPower, (x, v) => x.HudPower = v);
        Toggle("Jaringan tersambung atau terputus", s.HudNetwork, (x, v) => x.HudNetwork = v);
        Toggle("Headset dipasang atau dilepas", s.HudHeadset, (x, v) => x.HudHeadset = v);
        Toggle("Jeda musik saat headset dilepas", s.HeadsetPausesMusic, (x, v) => x.HeadsetPausesMusic = v);
        Toggle("Caps Lock", s.HudCapsLock, (x, v) => x.HudCapsLock = v);
        Note("Untuk Caps Lock, Windows mengirim setiap ketukan tombol ke Lekuk. Hanya Caps Lock yang diperiksa, yang lain langsung diabaikan dan tidak dicatat.");
        Action("Contoh indikator", "Coba", () => _app.Hud.Show(HudService.Volume(_app.System.Audio)));
    }

    private void BuildControl()
    {
        var s = _settings.Current;
        Header("Pusat Kontrol");
        Choice("Ukuran", [("Kecil", ControlSize.Small), ("Sedang", ControlSize.Medium), ("Besar", ControlSize.Large)], s.ControlSize, (x, v) => x.ControlSize = v);
        Header("Modul");
        VisibleList(s.ControlModules, ModuleName, (x, v) => x.ControlModules = v, 0);
        Action("Susunan bawaan", "Pulihkan", () =>
        {
            _settings.Update(x => (x.ControlModules, x.ControlSize) = (Enum.GetValues<ControlModule>(), ControlSize.Medium));
            Build();
        });
    }

    private static string ModuleName(ControlModule module) => module switch
    {
        ControlModule.Wifi => "Wi-Fi", ControlModule.Bluetooth => "Bluetooth", ControlModule.Hotspot => "Hotspot", ControlModule.Airplane => "Mode pesawat",
        ControlModule.Mute => "Senyap", ControlModule.Quiet => "Mode tenang", ControlModule.DarkMode => "Mode gelap", ControlModule.Lock => "Kunci",
        ControlModule.Capture => "Tangkap layar", ControlModule.Power => "Daya", ControlModule.Display => "Kecerahan layar", ControlModule.Sound => "Volume",
        ControlModule.Music => "Musik", ControlModule.Cast => "Cast", _ => "Proyeksi",
    };

    /// <summary>Daftar nilai enum yang bisa ditampilkan, disembunyikan, dan diurutkan.</summary>
    /// <param name="least">Jumlah paling sedikit yang harus tetap tampil.</param>
    private void VisibleList<TItem>(TItem[] shown, Func<TItem, string> name, Action<AppSettings, TItem[]> set, int least) where TItem : struct, Enum
    {
        foreach (var id in shown.Concat(Enum.GetValues<TItem>().Except(shown)))
        {
            int index = Array.IndexOf(shown, id);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(Move("\uE70E", "Naikkan", index > 0, () => Swap(index, index - 1)));
            panel.Children.Add(Move("\uE70D", "Turunkan", index >= 0 && index < shown.Length - 1, () => Swap(index, index + 1)));
            var box = new CheckBox { IsChecked = index >= 0, MinWidth = 0, Margin = new Thickness(12, 0, 0, 0), IsEnabled = index < 0 || shown.Length > least };
            box.Click += (_, _) => Change(index >= 0 ? [.. shown.Where((_, i) => i != index)] : [.. shown, id]);
            panel.Children.Add(box);
            Row(name(id), panel, box);
        }

        void Swap(int a, int b)
        {
            var next = shown.ToArray();
            (next[a], next[b]) = (next[b], next[a]);
            Change(next);
        }
        void Change(TItem[] next) { _settings.Update(s => set(s, next)); Build(); }
    }

    private void BuildHotkeys()
    {
        Header("Pintasan");
        Note("Berlaku di semua aplikasi. Klik kombinasinya lalu tekan tombol yang baru, atau Backspace untuk mengosongkan.");
        var keys = _settings.Current.Hotkeys;
        foreach (var key in keys)
        {
            var field = new Button { Content = Display(key), MinWidth = 170 };
            var on = new CheckBox { IsChecked = key.Enabled, MinWidth = 0, Margin = new Thickness(12, 0, 0, 0), IsEnabled = key.Keys.Length > 0 };
            on.Checked += (_, _) => Save(key with { Enabled = true });
            on.Unchecked += (_, _) => Save(key with { Enabled = false });
            field.Click += (_, _) => Record(field, key);
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(field);
            panel.Children.Add(on);
            Row(ActionName(key.Action), panel, on);
            System.Windows.Automation.AutomationProperties.SetName(field, T("Ubah pintasan {0}", T(ActionName(key.Action))));
            var twin = keys.FirstOrDefault(k => k.Action < key.Action && k.Combo is { } c && c == key.Combo);
            string? problem = twin is not null ? T("Kombinasi ini sudah dipakai untuk {0}.", T(ActionName(twin.Action)))
                : _app.Input.IsTaken(key.Action) ? T("Kombinasi ini sedang dipakai aplikasi lain, jadi belum berfungsi.") : null;
            if (problem is not null) Rows.Children.Add(new TextBlock { Text = problem, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -6, 0, 8), Foreground = Ui.Theme.Orange });
        }
        Action("Semua pintasan", "Kembalikan bawaan", () => { _settings.Update(s => s.Hotkeys = Hotkey.Defaults); Build(); });

        static string Display(Hotkey key) => KeyCombo.Parse(key.Keys)?.Display ?? T("Belum diatur");
        void Save(Hotkey changed)
        {
            _settings.Update(s => s.Hotkeys = [.. s.Hotkeys.Select(k => k.Action == changed.Action ? changed : k)]);
            Build();
        }

        void Record(Button field, Hotkey key)
        {
            field.Content = T("Tekan kombinasinya");
            _app.Input.Suspend(true);
            field.PreviewKeyDown += OnKey;
            field.LostKeyboardFocus += OnLeave;

            void Stop()
            {
                field.PreviewKeyDown -= OnKey;
                field.LostKeyboardFocus -= OnLeave;
                _app.Input.Suspend(false);
            }
            void OnLeave(object sender, KeyboardFocusChangedEventArgs e) { Stop(); field.Content = Display(key); }
            void OnKey(object sender, KeyEventArgs e)
            {
                e.Handled = true;
                var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
                if (pressed is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
                if (pressed == Key.Escape) { Stop(); field.Content = Display(key); return; }
                if (pressed == Key.Back && Keyboard.Modifiers == ModifierKeys.None) { Stop(); Save(key with { Keys = "", Enabled = false }); return; }
                // Urutan bit pada ModifierKeys sama dengan yang dipakai Windows untuk pintasan global.
                var combo = new KeyCombo((KeyModifiers)(int)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(pressed));
                if (!combo.IsUsable) { field.Content = T("Sertakan Ctrl, Alt, atau Win"); return; }
                Stop();
                Save(key with { Keys = combo.ToString(), Enabled = true });
            }
        }
    }

    private static string ActionName(HotkeyAction action) => action switch
    {
        HotkeyAction.PinNotch => "Sematkan notch", HotkeyAction.AskAi => "Tanya AI", HotkeyAction.Capture => "Tangkap layar", HotkeyAction.CaptureFull => "Tangkap seluruh layar",
        HotkeyAction.CaptureArea => "Tangkap area", HotkeyAction.Search => "Cari", HotkeyAction.ControlCenter => "Pusat Kontrol", HotkeyAction.Launcher => "Peluncur aplikasi",
        HotkeyAction.Shelf => "Rak dan clipboard", HotkeyAction.PowerMenu => "Menu daya", HotkeyAction.Prompter => "Mulai atau jeda prompter", _ => "Kunci Windows",
    };

    private void BuildCapture()
    {
        var s = _settings.Current;
        Header("Tangkapan layar");
        Toggle("Salin ke clipboard", s.CaptureCopy, (x, v) => x.CaptureCopy = v);
        Toggle("Simpan sebagai berkas", s.CaptureSave, (x, v) => x.CaptureSave = v);
        Toggle("Sertakan notch di gambar", s.CaptureShowsNotch, (x, v) => x.CaptureShowsNotch = v);
        Action(T("Folder: {0}", _app.Capture.Folder), "Ganti folder", () =>
        {
            var dialog = new OpenFolderDialog { Title = T("Folder tangkapan layar"), InitialDirectory = Directory.Exists(_app.Capture.Folder) ? _app.Capture.Folder : "" };
            if (dialog.ShowDialog(this) != true) return;
            _settings.Update(x => x.CaptureFolder = dialog.FolderName);
            Build();
        });
        if (s.CaptureFolder.Length > 0) Action("Folder bawaan Windows", "Pakai", () => { _settings.Update(x => x.CaptureFolder = ""); Build(); });
        Header("Pencarian");
        Toggle("Sertakan nama berkas", s.SearchFiles, (x, v) => x.SearchFiles = v);
        Note("Memakai indeks pencarian Windows di komputer ini. Teks yang dicari hanya dikirim ke internet bila Anda memilih baris \"di web\".");
    }

    private void BuildNotifications()
    {
        var s = _settings.Current;
        Header("Notifikasi Windows");
        var on = new CheckBox { IsChecked = s.WindowsNotifications, MinWidth = 0 };
        on.Click += async (_, _) =>
        {
            if (on.IsChecked != true) _settings.Update(x => x.WindowsNotifications = false);
            else if (!await _app.Notices.EnableAsync())
            {
                on.IsChecked = false;
                MessageBox.Show(this, T("Windows belum memberi izin. Aktifkan akses notifikasi untuk aplikasi desktop di Pengaturan Windows."), "Lekuk", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            Build();
        };
        Row("Teruskan ke notch", on, on);
        Note("Dibaca hanya di komputer ini dan tidak disimpan. Supaya pesan bawaan Windows tidak muncul dobel, nyalakan \"Jangan ganggu\" di Windows; notifikasinya tetap masuk ke notch.");
        if (!s.WindowsNotifications) return;
        Toggle("Munculkan sebagai pesan", s.NotificationPopups, (x, v) => x.NotificationPopups = v);
        Toggle("Tampilkan isi pesan", s.NotificationPreview, (x, v) => x.NotificationPreview = v);
        Action("Jangan ganggu di Windows", "Buka", () => Shell.Open("ms-settings:notifications"));
        var apps = _app.Notices.Today.Select(n => n.App).Concat(s.MutedApps).Where(a => a.Length > 0).Distinct().Order().ToList();
        if (apps.Count == 0) return;
        Header("Aplikasi yang boleh muncul");
        foreach (string app in apps)
            Toggle(app, !s.MutedApps.Contains(app), (x, v) => x.MutedApps = v ? [.. x.MutedApps.Where(a => a != app)] : [.. x.MutedApps, app]);
    }
}
