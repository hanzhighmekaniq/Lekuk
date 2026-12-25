using System.IO;
using System.Windows.Input;
using Lekuk.Core;
using Lekuk.Core.Docking;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Yang terjadi saat isi Dock diklik, digeser, atau menerima berkas.</summary>
public sealed class DockActions(AppServices app, DockHost host)
{
    public void Click(DockWindow window, DockTile tile, ModifierKeys keys)
    {
        switch (tile.Kind)
        {
            case DockKind.Separator: break;
            case DockKind.Start: app.ToggleStart(new(window.Device, window.CenterOf(tile), false)); break;
            case DockKind.Search: app.OpenPage(NotchPage.Search); break;
            case DockKind.Control: app.OpenPage(NotchPage.Control); break;
            case DockKind.Notes: app.OpenPage(NotchPage.Notes); break;
            case DockKind.Player: if (app.Media.Current is null) app.OpenPage(NotchPage.Music); else _ = app.Media.PlayPause(); break;
            case DockKind.Group: host.Menus.OpenGroup(window, tile); break;
            case DockKind.Downloads: host.Menus.OpenDownloads(window, tile); break;
            case DockKind.Desktop: ShellPlaces.ToggleDesktop(); break;
            case DockKind.Trash: Shell.Open(ShellPlaces.RecycleBin); break;
            default:
                if (tile.Running is { Windows.Length: > 0 } running && (keys & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) Switch(running);
                else Launch(window, tile);
                break;
        }
    }

    /// <summary>Seperti taskbar: mengaktifkan, memperkecil bila sudah aktif, dan bergiliran bila jendelanya lebih dari satu.</summary>
    public void Switch(RunningApp running)
    {
        var windows = running.Windows;
        nint active = host.Running.Active;
        if (windows.All(w => w.Handle != active)) AppWindows.Activate((windows.FirstOrDefault(w => !AppWindows.IsMinimized(w.Handle)) ?? windows[0]).Handle);
        else if (windows.Length == 1) AppWindows.Minimize(active);
        else AppWindows.Activate(windows[^1].Handle); // yang paling lama tidak dipakai, jadi semuanya kebagian giliran
    }

    /// <summary>Membuka jendela atau aplikasi baru.</summary>
    public void Launch(DockWindow window, DockTile tile)
    {
        if (tile.Kind != DockKind.App) return;
        bool opened = tile.Pin is { } pin ? Open(pin) : Shell.Open(tile.Running!.App.Target);
        // Aplikasi yang belum berjalan melompat sampai jendelanya muncul; yang sudah berjalan cukup sekali.
        if (opened) window.Bounce(tile, tile.Running is null ? 10 : 1);
    }

    public static bool Open(DockItem item) => Shell.Open(item.Target, item.Arguments);

    /// <param name="place">Urutan di antara ikon lain; -1 berarti dibuang dari Dock.</param>
    public void Drop(IReadOnlyList<DockTile> tiles, DockTile dragged, int place, DockTile? into)
    {
        var pin = dragged.Pin ?? PinOf(dragged.Running!.App);
        if (into?.Pin is { Kind: DockKind.Group } group && pin.Kind == DockKind.App)
        {
            Change(items => [.. items.Where(i => !ReferenceEquals(i, dragged.Pin)).Select(i => ReferenceEquals(i, group) ? group with { Items = [.. group.Items.Where(g => g.Target != pin.Target), pin] } : i)]);
            return;
        }
        if (place < 0)
        {
            if (dragged.Pin is not null) Unpin(dragged.Pin);
            return;
        }
        int before = tiles.Where(t => t != dragged).Take(place).Count(t => t.Pin is not null && !t.IsLeaving);
        Change(items =>
        {
            var next = items.Where(i => !ReferenceEquals(i, dragged.Pin)).ToList();
            next.Insert(Math.Min(before, next.Count), pin);
            return next;
        });
    }

    public void Pin(KnownApp known) => Add(PinOf(known));

    public void Unpin(DockItem item)
    {
        int place = Array.FindIndex(app.Settings.Current.DockItems, i => ReferenceEquals(i, item));
        if (place < 0) return;
        Change(items => items.Where(i => !ReferenceEquals(i, item)));
        app.Alerts.Show(new(T("Dilepas dari Dock"), item.Name.Length > 0 ? item.Name : T(DockText.Name(item.Kind)), "\uE77A")
        {
            Logged = false,
            Actions = [new(T("Kembalikan"), () => Change(items => DockItem.PutBack(items, item, place)))],
        });
    }

    public void Replace(DockItem old, DockItem? item) => Change(items => items.SelectMany(i => !ReferenceEquals(i, old) ? [i] : item is null ? Array.Empty<DockItem>() : [item]));

    /// <summary>Menambahkan setelah aplikasi terakhir. Yang sudah ada dilewati, dan yang tidak muat diberitahukan.</summary>
    public void Add(params DockItem[] added)
    {
        var items = app.Settings.Current.DockItems;
        var fresh = added.Where(a => items.All(i => i.Kind != DockKind.App || i.Target != a.Target || i.Arguments != a.Arguments)).ToArray();
        int room = DockItem.Most - items.Length;
        if (fresh.Length == 0 && added.Length > 0) app.Hud.Show(new("\uE73E", T("{0} sudah ada di Dock", added[0].Name)));
        if (fresh.Length > room) app.Hud.Show(new("\uE7BA", T("Dock sudah penuh, lepas isi lain dulu"), Warn: true));
        Change(now =>
        {
            var next = now.ToList();
            int last = next.FindLastIndex(i => i.Kind is DockKind.App or DockKind.Group);
            next.InsertRange(last < 0 ? next.Count(i => i.Kind is DockKind.Start or DockKind.Search) : last + 1, fresh.Take(Math.Max(0, room)));
            return next;
        });
    }

    /// <summary>Isi Dock untuk sebuah pintasan. Pintasannya disalin ke folder Lekuk, karena yang asli bisa dihapus atau dilepas dari taskbar.</summary>
    public static DockItem Keep(string dataFolder, ShortcutFile link, AppMatch match)
    {
        var item = match.Pin(link.Name, link.Path, link.Id, link.Target, link.Arguments);
        if (link.Path.Length == 0 || item.Target != link.Path) return item;
        try
        {
            string folder = Path.Combine(dataFolder, "pintasan"), copy = Path.Combine(folder, link.Name + ".lnk");
            Directory.CreateDirectory(folder);
            var bytes = File.ReadAllBytes(link.Path);
            for (int i = 2; File.Exists(copy) && !File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes); i++) copy = Path.Combine(folder, $"{link.Name} {i}.lnk");
            File.WriteAllBytes(copy, bytes);
            return item with { Target = copy };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return item; }
    }

    private void Change(Func<DockItem[], IEnumerable<DockItem>> change) => app.Settings.Update(s => s.DockItems = DockItem.Clean([.. change(s.DockItems)]));

    public static DockItem PinOf(KnownApp known) => new(DockKind.App, known.Name, known.Target);

    /// <summary>Berkas yang dijatuhkan: dibuang, dibuka dengan aplikasi itu, atau disematkan.</summary>
    public async void DropFiles(DockTile? tile, string[] files)
    {
        if (tile?.Kind == DockKind.Trash)
        {
            await Task.Run(() => ShellPlaces.Recycle(files));
            host.CheckTrash();
            return;
        }
        bool programs = files.All(f => Path.GetExtension(f).ToLowerInvariant() is ".lnk" or ".exe" or ".url" or ".appref-ms" || Directory.Exists(f));
        if (tile?.Kind == DockKind.App && !programs)
        {
            string program = tile.Running?.App.Path is { Length: > 0 } path ? path : tile.Pin is { } pin ? PathOf(pin) : "";
            if (program.Length > 0) { Shell.Open(program, string.Join(' ', files.Select(f => $"\"{f}\""))); return; }
            string id = tile.Running?.App.Target ?? tile.Pin!.Target;
            bool opened = id.StartsWith(AppMatch.Folder, StringComparison.OrdinalIgnoreCase) && await StaTask.Run(() => StoreApps.OpenFiles(id[AppMatch.Folder.Length..], files));
            if (!opened) app.Hud.Show(new("\uE783", T("{0} tidak bisa membuka berkas itu", tile.Title), Warn: true));
            return;
        }
        var shortcuts = await StaTask.Run(() => files.Select(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutFiles.Read(f) : new ShortcutFile(NameOf(f), f, "", "", "")).ToArray());
        Add([.. shortcuts.Select(p => p.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? Keep(app.Folder, p, host.Running.Match) : new DockItem(DockKind.App, p.Name, p.Path))]);
    }

    private static string NameOf(string path) => Directory.Exists(path) ? Core.Shelf.FileShelf.DisplayName(path) : Path.GetFileNameWithoutExtension(path);

    /// <summary>Berkas program di balik isi Dock ini; kosong untuk aplikasi Microsoft Store.</summary>
    public string PathOf(DockItem pin) => pin.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? pin.Target : host.Running.Match.PathOf(pin.Target);
}

public static class DockText
{
    public static string Name(DockKind kind) => kind switch
    {
        DockKind.Start => "Menu Mulai", DockKind.Search => "Cari", DockKind.Control => "Pusat Kontrol", DockKind.Notes => "Catatan", DockKind.Player => "Pemutar musik",
        DockKind.Downloads => "Unduhan", DockKind.Desktop => "Tampilkan desktop", DockKind.Trash => "Tempat Sampah", DockKind.Group => "Grup", DockKind.Separator => "Pemisah", _ => "Aplikasi",
    };

    public static string Icon(DockKind kind) => kind switch
    {
        DockKind.Start => "\uE80F", DockKind.Search => "\uE721", DockKind.Control => "\uE713", DockKind.Notes => "\uE70B", DockKind.Player => "\uE8D6", DockKind.Downloads => "\uE896",
        DockKind.Desktop => "\uE8FC", DockKind.Trash => "\uE74D", DockKind.Group => "\uF168", DockKind.Separator => "\uE76F", _ => "\uECAA",
    };
}
