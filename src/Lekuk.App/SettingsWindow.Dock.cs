using System.Windows;
using System.Windows.Controls;
using Lekuk.App.Docking;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Microsoft.Win32;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildDock()
    {
        var s = _settings.Current;
        Header("Dock");
        Rebuilding("Tampilkan Dock", s.DockOn, (x, v) => x.DockOn = v);
        if (!s.DockOn) Note("Aplikasi favorit dan yang sedang berjalan di bawah layar. Saat pertama dinyalakan, isinya diambil dari aplikasi yang tersemat di taskbar.");
        Toggle("Sembunyikan taskbar Windows", s.DockHideTaskbar, (x, v) => x.DockHideTaskbar = v);
        Note("Taskbar kembali sendiri saat Dock dimatikan atau HanzDeck ditutup, juga bila HanzDeck berhenti mendadak.");
        Toggle("Tampilkan di semua layar", s.DockAllScreens, (x, v) => x.DockAllScreens = v);

        Header("Susunan");
        var presets = new WrapPanel();
        foreach (var preset in DockPreset.All)
        {
            var button = new Button { Content = T(preset.Name), Margin = new Thickness(8, 0, 0, 0) };
            button.Click += (_, _) =>
            {
                _settings.Update(x =>
                {
                    (x.DockSize, x.DockMagnify, x.DockSpacing, x.DockMargin, x.DockCorner, x.DockRunning, x.DockLabels) = (preset.Size, preset.Magnify, preset.Spacing, preset.Margin, preset.Corner, preset.Running, preset.Labels);
                    x.DockItems = preset.Apply(x.DockItems);
                });
                Build();
                Say(T("Susunan {0} dipakai. Aplikasi yang tersemat tidak berubah.", T(preset.Name)));
            };
            presets.Children.Add(button);
        }
        Row("Susunan siap pakai", presets, presets);
        Choice("Bentuk", [("Melayang", DockLayout.Modern), ("Selebar layar, seperti taskbar", DockLayout.Taskbar)], s.DockLayout, (x, v) => x.DockLayout = v);
        Choice("Letak", [("Kiri", DockPlace.Left), ("Tengah", DockPlace.Center), ("Kanan", DockPlace.Right)], s.DockPlace, (x, v) => x.DockPlace = v);
        Range("Jarak dari tepi layar", 0, 40, 1, " px", s.DockMargin, (x, v) => x.DockMargin = v);
        Note("Jarak hanya berlaku untuk Dock melayang.");
        Choice("Ikon sistem dan jam", [("Hanya di Dock selebar layar", DockSystem.Wide), ("Selalu", DockSystem.Always), ("Tidak", DockSystem.Off)], s.DockSystem, (x, v) => x.DockSystem = v);
        Toggle("Sertakan ikon tersembunyi (uji coba)", s.DockTray, (x, v) => x.DockTray = v);
        Note("Ikon tersembunyi membuka panel milik Windows, yang tidak selalu mau tampil saat taskbar disembunyikan.");

        Header("Perilaku");
        Choice("Jendela maksimal", [("Berhenti di atas Dock", DockSpace.Reserve), ("Berada di belakang Dock", DockSpace.Over), ("Menutupi Dock", DockSpace.Under)], s.DockSpace, (x, v) => x.DockSpace = v);
        Choice("Sembunyikan Dock", [("Tidak pernah", DockHiding.Never), ("Saat tertutup jendela", DockHiding.WhenCovered), ("Selalu", DockHiding.Always)], s.DockHiding, (x, v) => x.DockHiding = v);
        Note("Dock yang tersembunyi muncul saat mouse menyentuh tepi bawah layar.");
        Toggle("Tampilkan aplikasi yang sedang berjalan", s.DockRunning, (x, v) => x.DockRunning = v);
        Toggle("Nama selalu tampil", s.DockLabels, (x, v) => x.DockLabels = v);
        Toggle("Jendela mengecil ke ikonnya di Dock", s.DockMinimize, (x, v) => x.DockMinimize = v);
        Toggle("Profil browser di menu klik kanan", s.DockProfiles, (x, v) => x.DockProfiles = v);

        Header("Tampilan");
        Range("Ukuran ikon", 28, 80, 2, " px", s.DockSize, (x, v) => x.DockSize = v);
        Range("Pembesaran saat ditunjuk", 100, 200, 5, "%", s.DockMagnify, (x, v) => x.DockMagnify = v);
        Range("Jarak antar ikon", 0, 24, 1, " px", s.DockSpacing, (x, v) => x.DockSpacing = v);
        Choice("Tema", [("Sama dengan notch", PartTheme.Same), ("Gelap", PartTheme.Dark), ("Terang", PartTheme.Light)], s.DockTheme, (x, v) => x.DockTheme = v);
        Choice("Bahan", [("Kaca", DockMaterial.Glass), ("Polos", DockMaterial.Flat)], s.DockMaterial, (x, v) => x.DockMaterial = v);
        Range("Keburaman kaca", 0, 100, 5, "%", s.DockBlur, (x, v) => x.DockBlur = v);
        Range("Kepekatan warna", 0, 100, 5, "%", s.DockOpacity, (x, v) => x.DockOpacity = v);
        Range("Kepekatan latar", 20, 100, 5, "%", s.DockFade, (x, v) => x.DockFade = v);
        Range("Lengkung sudut", 0, 40, 1, " px", s.DockCorner, (x, v) => x.DockCorner = v);
        Toggle("Garis tepi", s.DockBorder, (x, v) => x.DockBorder = v);
        IconPack();

        Header("Isi Dock");
        Note("Ikon juga bisa digeser langsung di Dock. Geser keluar untuk melepasnya, atau klik kanan untuk pilihan lain.");
        ItemList(x => x.DockItems, i => i.Name.Length > 0 ? i.Kind == DockKind.Group ? T("Grup {0}", T(i.Name)) : i.Name : T(DockText.Name(i.Kind)), (x, v) => x.DockItems = v);
        Action("Aplikasi, berkas, folder, atau alamat web", "Tambah aplikasi", () =>
        {
            if (AppPicker.Pick(_app, this) is not { } item) return;
            AddItem(new(DockKind.App, item.Name, item.Target));
        });
        var special = new ComboBox { Width = 222 };
        DockKind[] kinds = [.. Enum.GetValues<DockKind>().Where(k => k != DockKind.App && (!DockItem.IsSingle(k) || s.DockItems.All(i => i.Kind != k)))];
        special.Items.Add(T("Pilih"));
        foreach (var kind in kinds) special.Items.Add(T(DockText.Name(kind)));
        special.SelectedIndex = 0;
        special.SelectionChanged += (_, _) => { if (special.SelectedIndex > 0) AddItem(new(kinds[special.SelectedIndex - 1])); };
        Row("Tambah isi khusus", special, special);
        Action("Kembalikan isi Dock dari taskbar", "Ambil ulang", () => { _settings.Update(x => (x.DockItems, x.DockSeeded) = (DockItem.Defaults, false)); Later(); });

        void AddItem(DockItem item)
        {
            bool room = _settings.Current.DockItems.Length < DockItem.Most;
            _settings.Update(x => x.DockItems = item.Kind == DockKind.Separator ? DockItem.Separate(x.DockItems, x.DockItems.Length) : [.. x.DockItems, item]);
            Build();
            if (!room) Say(T("Dock sudah penuh, lepas isi lain dulu"));
        }
    }

    // Isinya baru lengkap sesaat setelah pengaturannya berubah.
    private async void Later() { await Task.Delay(1500); if (IsLoaded) Build(); }

    private void Rebuilding(string label, bool current, Action<AppSettings, bool> set) => Toggle(label, current, (x, v) => { set(x, v); Dispatcher.BeginInvoke(Build); });

    private void IconPack()
    {
        string current = _settings.Current.DockIconFolder;
        var name = new TextBlock { Text = current.Length == 0 ? T("Ikon asli Windows") : Core.Shelf.FileShelf.DisplayName(current), MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Opacity = 0.72 };
        var pick = new Button { Content = T("Pilih folder") };
        pick.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = T("Folder paket ikon") };
            if (dialog.ShowDialog(this) == true) Set(dialog.FolderName);
        };
        var panel = new WrapPanel { Children = { name, pick } };
        if (current.Length > 0)
        {
            var clear = new Button { Content = T("Hapus"), Margin = new Thickness(8, 0, 0, 0) };
            clear.Click += (_, _) => Set("");
            panel.Children.Add(clear);
        }
        Row("Paket ikon", panel, pick);
        Note("Folder berisi gambar SVG atau PNG yang dinamai seperti aplikasinya, misalnya spotify.svg. Aplikasi tanpa gambar tetap memakai ikon aslinya.");

        void Set(string folder) { _settings.Update(x => x.DockIconFolder = folder); Build(); }
    }

    private void BuildTopBar()
    {
        var s = _settings.Current;
        Header("Bar atas");
        Toggle("Tampilkan bar atas", s.BarOn, (x, v) => x.BarOn = v);
        Note("Bar tipis di belakang notch, terpisah dari Dock. Aplikasi yang memakai menu klasik Windows, seperti File dan Edit, menunya ikut tampil di sini.");
        Toggle("Tampilkan di semua layar", s.BarAllScreens, (x, v) => x.BarAllScreens = v);
        Toggle("Tampilkan bar dan notch saat kursor di tepi atas", s.BarAutoHide, (x, v) => { x.BarAutoHide = v; Dispatcher.BeginInvoke(Build); });
        if (!s.BarAutoHide) Toggle("Sembunyikan saat jendela dimaksimalkan", s.BarHideMaximized, (x, v) => x.BarHideMaximized = v);

        Header("Tampilan");
        Range("Tinggi bar", 24, 44, 1, " px", s.BarHeight, (x, v) => x.BarHeight = v);
        Choice("Warna", [("Sama dengan notch", ""), ("Gelap", "#121215"), ("Terang", "#FAFAFC"), ("Aksen", "aksen"), ("Biru malam", "#16213A"), ("Anggur", "#3A1626")], s.BarColor, (x, v) => x.BarColor = v);
        Choice("Bahan", [("Kaca", DockMaterial.Glass), ("Polos", DockMaterial.Flat)], s.BarMaterial, (x, v) => x.BarMaterial = v);
        Range("Kepekatan warna", 0, 100, 5, "%", s.BarOpacity, (x, v) => x.BarOpacity = v);
        Toggle("Persentase baterai", s.BarBatteryPercent, (x, v) => x.BarBatteryPercent = v);
        Toggle("Tanggal di sebelah jam", s.BarDate, (x, v) => x.BarDate = v);
        Toggle("Jam menampilkan detik", s.BarSeconds, (x, v) => x.BarSeconds = v);

        Header("Isi kiri");
        VisibleBar(x => x.BarLeft, (x, v) => x.BarLeft = v);
        Header("Isi kanan");
        VisibleBar(x => x.BarRight, (x, v) => x.BarRight = v);
        Note("Suhu, GPU, dan kipas hanya tampil bila sensornya bisa dibaca. Banyak laptop tidak membuka putaran kipasnya.");
        Note("Ikon tersembunyi masih uji coba: membuka panel milik Windows, yang tidak selalu mau tampil saat taskbar disembunyikan.");
    }

    // Isi yang belum dipakai di sisi mana pun bisa ditambahkan ke sisi ini.
    private void VisibleBar(Func<AppSettings, BarItem[]> get, Action<AppSettings, BarItem[]> set)
    {
        ItemList(get, i => T(BarText.Name(i)), set);
        var s = _settings.Current;
        BarItem[] free = [.. Enum.GetValues<BarItem>().Except(s.BarLeft).Except(s.BarRight)];
        if (free.Length == 0) return;
        var box = new ComboBox { Width = 222 };
        box.Items.Add(T("Pilih"));
        foreach (var item in free) box.Items.Add(T(BarText.Name(item)));
        box.SelectedIndex = 0;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex > 0) _settings.Update(x => set(x, [.. get(x), free[box.SelectedIndex - 1]]));
        };
        Row("Tambah", box, box);
    }

    private void BuildStart()
    {
        var s = _settings.Current;
        Header("Menu Mulai");
        Action("Aplikasi tersemat, semua aplikasi, dan pencarian", "Buka", () => _app.ToggleStart(null));
        Toggle("Tombol Windows membuka menu ini", s.StartWindowsKey, (x, v) => x.StartWindowsKey = v);
        Note("Pintasan lain seperti Win+E dan Win+D tetap bekerja. Di aplikasi layar penuh, tombol Windows dibiarkan membuka menu bawaan.");
        Choice("Gaya", [("Klasik", StartStyle.Classic), ("Laci selebar layar", StartStyle.Drawer)], s.StartStyle, (x, v) => x.StartStyle = v);
        Choice("Letak", [("Di dekat tombolnya", StartPlace.Auto), ("Kiri", StartPlace.Left), ("Tengah", StartPlace.Center), ("Kanan", StartPlace.Right)], s.StartPlace, (x, v) => x.StartPlace = v);
        Choice("Ukuran", [("Kecil", StartSize.Small), ("Sedang", StartSize.Medium), ("Besar", StartSize.Large)], s.StartSize, (x, v) => x.StartSize = v);
        Note("Letak dan ukuran hanya berlaku untuk gaya klasik.");
        Choice("Logo tombol", [("HanzDeck", StartLogo.Lekuk), ("Windows", StartLogo.Windows), ("Kisi titik", StartLogo.Grid), ("Gambar sendiri", StartLogo.Image)], s.StartLogo, (x, v) => { x.StartLogo = v; Dispatcher.BeginInvoke(Build); });
        if (s.StartLogo == StartLogo.Image)
        {
            var pick = new Button { Content = s.StartImage.Length == 0 ? T("Pilih gambar") : T("Ganti gambar") };
            pick.Click += (_, _) =>
            {
                var dialog = new OpenFileDialog { Title = T("Pilih gambar"), Filter = T("Gambar") + "|" + string.Join(';', DockIcons.Types.Select(t => "*" + t)) };
                if (dialog.ShowDialog(this) != true) return;
                _settings.Update(x => x.StartImage = dialog.FileName);
                Build();
            };
            Row(s.StartImage.Length == 0 ? "Gambar logo" : System.IO.Path.GetFileName(s.StartImage), pick, pick);
        }
        Header("Sematan");
        ItemList(x => x.StartPins, i => i.Name, (x, v) => x.StartPins = v);
        Action("Aplikasi, berkas, folder, atau alamat web", "Tambah sematan", () =>
        {
            if (AppPicker.Pick(_app, this) is not { } item) return;
            _settings.Update(x => x.StartPins = [.. x.StartPins, new(DockKind.App, item.Name, item.Target)]);
            Build();
        });
        Action("Samakan dengan Menu Mulai Windows", "Ambil ulang", () => { _settings.Update(x => (x.StartPins, x.StartSeeded) = ([], false)); Say(T("Sematannya diambil saat menu ini dibuka lagi.")); Build(); });
    }

    private void BuildStage()
    {
        var s = _settings.Current;
        Header("Stage Manager");
        Toggle("Tampilkan jajaran aplikasi di tepi layar", s.StageOn, (x, v) => x.StageOn = v);
        Note("Gulir untuk melihat semua jendela sesuai urutan Dock. Saat tertutup aplikasi lain, arahkan kursor ke tepi layar untuk membukanya.");
        Choice("Sisi", [("Kiri", StageSide.Left), ("Kanan", StageSide.Right)], s.StageSide, (x, v) => x.StageSide = v);
        Choice("Di tampilan desktop", [("Selalu tampil", false), ("Hanya saat di-hover", true)], s.StageAutoHide, (x, v) => x.StageAutoHide = v);
        Note("Hanya saat di-hover: jajarannya sembunyi, lalu muncul ketika kursor diarahkan ke tepi layar.");
        Range("Jendela yang terlihat", 2, 6, 1, "", s.StageCount, (x, v) => x.StageCount = v);
        Toggle("Satu aplikasi pada satu waktu", s.StageSingle, (x, v) => x.StageSingle = v);
        Note("Jendela aplikasi lain diperkecil saat Anda berpindah. Jendela yang selalu di atas dibiarkan.");
    }
}
