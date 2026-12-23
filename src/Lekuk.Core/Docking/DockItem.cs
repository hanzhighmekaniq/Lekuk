namespace Lekuk.Core.Docking;

public enum DockKind { App, Group, Separator, Start, Search, Control, Notes, Player, Downloads, Desktop, Trash }

/// <summary>Satu isi Dock.</summary>
/// <param name="Target">Untuk aplikasi: bisa langsung dijalankan lewat shell.</param>
/// <param name="Icon">Berkas gambar pilihan pengguna; kosong berarti ikon aslinya.</param>
public sealed record DockItem(DockKind Kind, string Name = "", string Target = "", string Icon = "", string Arguments = "")
{
    /// <summary>Identitas jendela aplikasinya bila tidak terbaca dari Target, misalnya aplikasi web yang hanya punya pintasan.</summary>
    public string Id { get; init; } = "";

    /// <summary>Isi grup.</summary>
    public DockItem[] Items { get; init; } = [];

    /// <summary>Hanya ada satu di Dock: menambahkannya lagi tidak ada gunanya.</summary>
    public static bool IsSingle(DockKind kind) => kind is not (DockKind.App or DockKind.Group or DockKind.Separator);

    public const int Most = 40;

    public static DockItem[] Defaults =>
    [
        new(DockKind.Start), new(DockKind.App, "File Explorer", @"shell:AppsFolder\Microsoft.Windows.Explorer"),
        new(DockKind.Separator), new(DockKind.Downloads), new(DockKind.Trash),
    ];

    /// <summary>Membuang isi yang rusak, isi tunggal yang berulang, dan pemisah yang bertumpuk.</summary>
    public static DockItem[] Clean(DockItem[]? items)
    {
        var result = new List<DockItem>();
        foreach (var item in items ?? [])
        {
            if (item is null || result.Count >= Most) continue;
            if (item.Kind == DockKind.App && item.Target is not { Length: > 0 }) continue;
            if (IsSingle(item.Kind) && result.Any(r => r.Kind == item.Kind)) continue;
            if (item.Kind == DockKind.Separator && (result.Count == 0 || result[^1].Kind == DockKind.Separator)) continue;
            var inside = item.Kind == DockKind.Group ? Clean(item.Items).Where(i => i.Kind == DockKind.App).ToArray() : [];
            result.Add(item with { Name = item.Name ?? "", Target = item.Target ?? "", Icon = item.Icon ?? "", Arguments = item.Arguments ?? "", Id = item.Id ?? "", Items = inside });
        }
        if (result.Count > 0 && result[^1].Kind == DockKind.Separator) result.RemoveAt(result.Count - 1);
        return [.. result];
    }

    // Record membandingkan array menurut alamatnya; di sini yang penting isinya.
    public bool Equals(DockItem? other) => other is not null && (Kind, Name, Target, Icon, Arguments, Id) == (other.Kind, other.Name, other.Target, other.Icon, other.Arguments, other.Id) && Items.AsSpan().SequenceEqual(other.Items);
    public override int GetHashCode() => HashCode.Combine(Kind, Name, Target, Icon, Arguments, Items.Length);
}

public enum DockPlace { Left, Center, Right }
public enum DockLayout { Modern, Taskbar }
public enum DockMaterial { Glass, Flat }
/// <summary>Yang terjadi saat ada jendela di tempat Dock.</summary>
public enum DockSpace { Reserve, Over, Under }
public enum DockHiding { Never, WhenCovered, Always }

/// <summary>Susunan siap pakai; hanya mengubah ukuran dan perilaku, bukan aplikasi yang tersemat.</summary>
public sealed record DockPreset(string Name, int Size, int Magnify, int Spacing, int Margin, int Corner, bool Running, bool Labels, DockKind[] Extras)
{
    public static readonly DockPreset[] All =
    [
        new("Ringkas", 36, 100, 4, 6, 14, true, false, [DockKind.Start]),
        new("Kerja", 44, 130, 6, 8, 18, true, false, [DockKind.Start, DockKind.Search, DockKind.Downloads, DockKind.Desktop, DockKind.Trash]),
        new("Media", 56, 160, 8, 10, 24, false, false, [DockKind.Start, DockKind.Player, DockKind.Control, DockKind.Downloads]),
    ];

    /// <summary>Isi khusus diganti sesuai susunan ini; aplikasi dan grup pengguna tetap di tempatnya.</summary>
    public DockItem[] Apply(DockItem[] items)
    {
        var apps = items.Where(i => i.Kind is DockKind.App or DockKind.Group);
        DockKind[] front = [DockKind.Start, DockKind.Search];
        return DockItem.Clean([.. Extras.Where(front.Contains).Select(k => new DockItem(k)), .. apps, new(DockKind.Separator), .. Extras.Except(front).Select(k => new DockItem(k))]);
    }
}
