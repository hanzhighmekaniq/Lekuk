using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Docking;

/// <summary>Panel yang muncul dari Dock: menu klik kanan, isi grup, dan unduhan terbaru.</summary>
public sealed class DockMenus(AppServices app, DockHost host)
{
    private const int MostWindows = 8, MostFiles = 9;
    private Flyout? _open;

    public bool IsOpenOn(DockWindow window) => _open is { IsOpen: true } menu && menu.Owner == window;

    private Flyout Create(DockWindow window, double width)
    {
        _open?.Close();
        var menu = _open = new Flyout(window, width);
        menu.Closed += window.Wake; // Dock yang disembunyikan boleh turun lagi
        return menu;
    }

    public void Open(DockWindow window, DockTile? tile)
    {
        var menu = Create(window, 268);
        Fill(menu, window, tile);
        menu.OpenBeside(tile is null ? window.PlateArea : window.RestOf(tile), true);
    }

    private void Fill(Flyout menu, DockWindow window, DockTile? tile)
    {
        menu.Items.Clear();
        if (tile is not null && tile.Kind != DockKind.Separator) menu.Title(tile.Title);
        switch (tile?.Kind)
        {
            case DockKind.App: App(menu, window, tile); break;
            case DockKind.Group:
                menu.Item("\uE8AC", T("Ubah nama"), () => Rename(menu, tile.Pin!), true);
                menu.Item("\uE70F", T("Pisahkan isinya"), () => app.Settings.Update(s => s.DockItems = DockItem.Clean([.. s.DockItems.SelectMany(i => ReferenceEquals(i, tile.Pin) ? i.Items : [i])])));
                break;
            case DockKind.Trash:
                menu.Item("\uE8E5", T("Buka"), () => Shell.Open(ShellPlaces.RecycleBin));
                var empty = menu.Item("\uE74D", T("Kosongkan Tempat Sampah"), () => { ShellPlaces.EmptyRecycleBin(window.Handle); host.CheckTrash(); });
                empty.IsEnabled = !host.IsTrashEmpty;
                break;
            case DockKind.Downloads: menu.Item("\uE8E5", T("Buka folder Unduhan"), () => Shell.Open(ShellPlaces.Downloads)); break;
            case DockKind.Player: Player(menu); break;
            case DockKind.Start:
                menu.Item("\uE713", T("Pengaturan Windows"), () => Shell.Open("ms-settings:"));
                menu.Item("\uE9D9", T("Pengelola Tugas"), () => Shell.Open("taskmgr.exe"));
                menu.Item("\uE756", T("Terminal"), () => Shell.Open("wt.exe"));
                menu.Item("\uE7E8", T("Daya"), () => { menu.Items.Clear(); menu.Title(T("Daya")); PowerMenu.Fill(menu); }, true);
                menu.Item("\uE115", T("Pengaturan Menu Mulai"), () => app.OpenSettings("Menu Mulai"));
                break;
            case null or DockKind.Separator:
                menu.Item("\uE710", T("Tambah aplikasi"), AddApp);
                menu.Item(DockText.Icon(DockKind.Separator), T("Tambah pemisah"), () => AddSeparator(tile?.Pin));
                break;
        }
        menu.Line();
        if (tile is { Pin: { } pin }) menu.Item("\uE77A", T("Lepas dari Dock"), () => host.Actions.Unpin(pin));
        menu.Item("\uE713", T("Pengaturan Dock"), () => app.OpenSettings("Dock"));
    }

    // Ditaruh sebelum bagian khusus di ujung, atau setelah aplikasi terakhir bila di sana sudah ada pemisah.
    private void AddSeparator(DockItem? beside) => app.Settings.Update(s =>
    {
        var items = s.DockItems.ToList();
        int middle = beside is null ? items.Count / 2 : items.IndexOf(beside) / 2;
        items.Insert(Math.Clamp(middle, 1, Math.Max(1, items.Count)), new(DockKind.Separator));
        s.DockItems = DockItem.Clean([.. items]);
    });

    private void App(Flyout menu, DockWindow window, DockTile tile)
    {
        var windows = tile.Running?.Windows ?? [];
        foreach (var w in windows.Take(MostWindows)) menu.Items.Add(WindowRow(menu, w));
        if (windows.Length > MostWindows) menu.Note(T("dan {0} jendela lain", windows.Length - MostWindows));
        if (windows.Length > 0) menu.Line();
        menu.Item("\uE78B", windows.Length > 0 ? T("Jendela baru") : T("Buka"), () => host.Actions.Launch(window, tile));

        string program = tile.Running?.App.Path is { Length: > 0 } path ? path : tile.Pin is { } known ? host.Actions.PathOf(known) : "";
        bool web = tile.Pin?.Target.Contains("_crx_") == true || tile.Running?.App.Target.Contains("_crx_") == true;
        foreach (var profile in web ? [] : Profiles(program)) menu.Item("\uE77B", T("Buka sebagai {0}", profile.Name), () => Shell.Open(program, BrowserProfiles.Argument(profile)));
        if (program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(program) && !web) menu.Item("\uE838", T("Buka lokasi berkas"), () => Shell.Open("explorer.exe", $"/select,\"{program}\""));

        menu.Line();
        if (tile.Pin is { } pin)
        {
            menu.Item("\uE8B9", T("Ganti ikon"), () => PickIcon(pin));
            if (pin.Icon.Length > 0) menu.Item("\uE7A7", T("Pakai ikon asli"), () => host.Actions.Replace(pin, pin with { Icon = "" }));
            menu.Item(DockText.Icon(DockKind.Group), T("Masukkan ke grup"), () => Groups(menu, pin), true);
        }
        else menu.Item("\uE718", T("Sematkan di Dock"), () => host.Actions.Pin(tile.Running!.App));
        if (windows.Length > 0) menu.Item("\uE8BB", windows.Length > 1 ? T("Tutup semua jendela") : T("Tutup jendela"), () => { foreach (var w in windows) AppWindows.Close(w.Handle); });
    }

    private static Grid WindowRow(Flyout menu, AppWindow window)
    {
        var row = new Grid();
        var line = new DockPanel { Height = 32 };
        var glyph = Make.Glyph(window.IsMinimized ? "\uE921" : "\uE737", 12);
        glyph.Width = 26;
        line.Children.Add(glyph);
        line.Children.Add(new TextBlock { Text = window.Title, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 34, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var open = Make.Clickable(line, () => { menu.Close(); AppWindows.Activate(window.Handle); }, "RowButton");
        open.Padding = new Thickness(4, 0, 4, 0);
        AutomationProperties.SetName(open, window.Title);
        var close = Make.IconButton("\uE8BB", T("Tutup jendela ini"), () => { AppWindows.Close(window.Handle); row.Visibility = Visibility.Collapsed; }, true);
        (close.HorizontalAlignment, close.Margin) = (HorizontalAlignment.Right, new Thickness(0, 0, 4, 0));
        row.Children.Add(open);
        row.Children.Add(close);
        return row;
    }

    private static BrowserProfile[] Profiles(string program)
    {
        var known = BrowserProfiles.Known.FirstOrDefault(k => Path.GetFileName(program).Equals(k.Program, StringComparison.OrdinalIgnoreCase));
        if (known.Data is null) return [];
        try
        {
            var profiles = BrowserProfiles.Read(File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), known.Data, "Local State")));
            return profiles.Length < 2 ? [] : [.. profiles.Take(8)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private void Groups(Flyout menu, DockItem pin)
    {
        menu.Items.Clear();
        menu.Title(T("Masukkan ke grup"));
        foreach (var group in app.Settings.Current.DockItems.Where(i => i.Kind == DockKind.Group))
            menu.Item(DockText.Icon(DockKind.Group), group.Name.Length > 0 ? group.Name : T("Grup"), () => Move(items => [.. items.Select(i => ReferenceEquals(i, group) ? group with { Items = [.. group.Items, pin] } : i)]));
        menu.Item("\uE710", T("Grup baru"), () => Move(items => items, new DockItem(DockKind.Group, T("Grup")) { Items = [pin] }));

        void Move(Func<IEnumerable<DockItem>, IEnumerable<DockItem>> change, DockItem? instead = null) => app.Settings.Update(s =>
            s.DockItems = DockItem.Clean([.. change(s.DockItems).SelectMany(i => !ReferenceEquals(i, pin) ? [i] : instead is null ? Array.Empty<DockItem>() : [instead])]));
    }

    private void Rename(Flyout menu, DockItem group)
    {
        menu.Items.Clear();
        menu.Title(T("Nama grup"));
        var box = new TextBox { Text = group.Name, MaxLength = 40, Margin = new Thickness(6, 0, 6, 8) };
        AutomationProperties.SetName(box, T("Nama grup"));
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        menu.Items.Add(box);
        var save = Make.Button(T("Simpan"), Save, true);
        (save.HorizontalAlignment, save.Margin) = (HorizontalAlignment.Right, new Thickness(6, 0, 6, 6));
        menu.Items.Add(save);
        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };

        void Save() { menu.Close(); host.Actions.Replace(group, group with { Name = box.Text.Trim() }); }
    }

    private void Player(Flyout menu)
    {
        if (app.Media.Current is { } media)
        {
            menu.Note(media.Artist);
            menu.Item(media.IsPlaying ? "\uE769" : "\uE768", media.IsPlaying ? T("Jeda") : T("Putar"), () => _ = app.Media.PlayPause());
            menu.Item("\uE892", T("Sebelumnya"), () => _ = app.Media.Previous());
            menu.Item("\uE893", T("Berikutnya"), () => _ = app.Media.Next());
        }
        menu.Item("\uE8D6", T("Buka halaman musik"), () => app.OpenPage(NotchPage.Music));
    }

    public void AddApp()
    {
        if (AppPicker.Pick(app, null) is { } item) host.Actions.Add(new DockItem(DockKind.App, item.Name, item.Target));
    }

    private void PickIcon(DockItem pin)
    {
        var dialog = new OpenFileDialog { Title = T("Pilih ikon"), Filter = T("Ikon dan gambar") + "|" + string.Join(';', DockIcons.Types.Select(t => "*" + t)) };
        if (dialog.ShowDialog() == true) host.Actions.Replace(pin, pin with { Icon = dialog.FileName });
    }

    /// <summary>Isi grup sebagai kisi ikon kecil.</summary>
    public void OpenGroup(DockWindow window, DockTile tile)
    {
        var group = tile.Pin!;
        int columns = Math.Clamp((int)Math.Ceiling(Math.Sqrt(group.Items.Length)), 3, 5);
        var menu = Create(window, columns * 84 + 18);
        menu.Title(group.Name.Length > 0 ? group.Name : T("Grup"));
        if (group.Items.Length == 0) menu.Note(T("Grup ini masih kosong. Geser ikon aplikasi ke atasnya untuk mengisi."));
        var grid = new WrapPanel();
        foreach (var item in group.Items)
        {
            var running = host.Running.Apps.FirstOrDefault(r => host.Running.Match.Is(item, r.App));
            var image = new Image { Width = 40, Height = 40 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Load(image, item);
            var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 3, 0, 1), Visibility = running is null ? Visibility.Hidden : Visibility.Visible };
            dot.SetResourceReference(Border.BackgroundProperty, "FgDim");
            var content = new StackPanel { Children = { image, dot, new TextBlock { Text = item.Name, FontSize = 12, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } } };
            var button = Make.Clickable(content, () =>
            {
                menu.Close();
                if (running is not null && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) host.Actions.Switch(running); else DockActions.Open(item);
            });
            (button.Width, button.Height, button.Padding) = (84, 80, new Thickness(4));
            AutomationProperties.SetName(button, item.Name);
            button.MouseRightButtonUp += (_, e) => { e.Handled = true; ItemMenu(menu, group, item); };
            grid.Children.Add(button);
        }
        menu.Items.Add(grid);
        menu.OpenBeside(window.RestOf(tile), true);

        async void Load(Image image, DockItem item) => image.Source = await DockIcons.GetAsync(item.Target, item.Name, item.Icon, app.Settings.Current.DockIconFolder, 80);
    }

    private void ItemMenu(Flyout menu, DockItem group, DockItem item)
    {
        menu.Items.Clear();
        menu.Title(item.Name);
        menu.Item("\uE78B", T("Buka"), () => DockActions.Open(item));
        menu.Item("\uE70F", T("Keluarkan dari grup"), () => app.Settings.Update(s => s.DockItems = DockItem.Clean([.. s.DockItems.SelectMany(i => !ReferenceEquals(i, group) ? [i] : new[] { group with { Items = [.. group.Items.Where(g => !ReferenceEquals(g, item))] }, item })])));
        menu.Item("\uE77A", T("Hapus dari grup"), () => host.Actions.Replace(group, group with { Items = [.. group.Items.Where(g => !ReferenceEquals(g, item))] }));
    }

    /// <summary>Unduhan terbaru, seperti tumpukan di Dock macOS.</summary>
    public async void OpenDownloads(DockWindow window, DockTile tile)
    {
        string folder = ShellPlaces.Downloads;
        var files = await Task.Run(() => Recent(folder));
        var menu = Create(window, 320);
        menu.Title(T("Unduhan"));
        if (files.Count == 0) menu.Note(T("Belum ada berkas di folder Unduhan."));
        foreach (var file in files) menu.Items.Add(FileRow(menu, file));
        menu.Line();
        menu.Item("\uE8E5", T("Buka folder Unduhan"), () => Shell.Open(folder));
        menu.OpenBeside(window.RestOf(tile), true);
    }

    private static List<FileSystemInfo> Recent(string folder)
    {
        try
        {
            return [.. new DirectoryInfo(folder).EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && f.Extension is not (".crdownload" or ".part" or ".tmp"))
                .OrderByDescending(f => f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime).Take(MostFiles)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static Button FileRow(Flyout menu, FileSystemInfo file)
    {
        var icon = new Image { Width = 24, Height = 24, Margin = new Thickness(2, 0, 8, 0) };
        Make.LoadIcon(icon, file.FullName, 48);
        var line = new DockPanel { Height = 40 };
        var when = Make.Text(Ago(file.LastWriteTime > file.CreationTime ? file.LastWriteTime : file.CreationTime), "Dim", 12);
        DockPanel.SetDock(when, System.Windows.Controls.Dock.Right);
        line.Children.Add(when);
        line.Children.Add(icon);
        line.Children.Add(new TextBlock { Text = file.Name, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var row = Make.Clickable(line, () => { menu.Close(); Shell.Open(file.FullName); }, "RowButton");
        row.Padding = new Thickness(4, 0, 6, 0);
        AutomationProperties.SetName(row, file.Name);
        // Bisa diseret langsung ke aplikasi lain.
        Point? from = null;
        row.PreviewMouseLeftButtonDown += (_, e) => from = e.GetPosition(row);
        row.PreviewMouseMove += (_, e) =>
        {
            if (from is not { } start || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(row) - start).Length < 8) return;
            from = null;
            DragDrop.DoDragDrop(row, new DataObject(DataFormats.FileDrop, new[] { file.FullName }), DragDropEffects.Copy | DragDropEffects.Link);
        };
        row.PreviewMouseLeftButtonUp += (_, _) => from = null;
        return row;
    }

    private static string Ago(DateTime at) => (DateTime.Now - at) switch
    {
        { TotalMinutes: < 1 } => T("baru saja"),
        { TotalMinutes: < 60 } gap => T("{0} mnt", (int)gap.TotalMinutes),
        { TotalHours: < 24 } gap => T("{0} jam", (int)gap.TotalHours),
        { TotalDays: < 7 } gap => T("{0} hari", (int)gap.TotalDays),
        _ => at.ToString("d MMM", L.Culture),
    };
}
