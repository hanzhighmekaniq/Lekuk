namespace Lekuk.Core.Shelf;

/// <param name="Small">Gambar kecil untuk daftar.</param>
/// <param name="Hash">Sidik pikselnya, untuk mengenali gambar yang sama.</param>
public sealed record ClipImage(byte[] Png, byte[] Small, int Width, int Height, string Hash);

/// <param name="Text">Kosong untuk gambar.</param>
public sealed record ClipItem(int Id, string Text, DateTimeOffset At, bool IsPinned, ClipImage? Image = null)
{
    /// <summary>Sama untuk isi yang sama.</summary>
    public string Key => Image?.Hash ?? Text;
}

/// <summary>Riwayat teks dan gambar yang hanya ada di memori.</summary>
public sealed class ClipboardHistory
{
    public const int MaxLength = 200_000;
    /// <summary>Jumlah semua gambar yang diingat, supaya memorinya tidak membengkak.</summary>
    public const long MaxImageBytes = 48_000_000;

    private readonly List<ClipItem> _items = [];
    private int _nextId;
    private int _limit = 30;

    public IReadOnlyList<ClipItem> Items => _items;
    public event Action? Changed;

    public int Limit
    {
        get => _limit;
        set
        {
            _limit = Math.Clamp(value, 5, 200);
            if (Trim()) Changed?.Invoke();
        }
    }

    public void Add(string text, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return;
        Put(new(_nextId++, text, now, false));
    }

    public void Add(ClipImage image, DateTimeOffset now)
    {
        if (image.Png.Length <= MaxImageBytes) Put(new(_nextId++, "", now, false, image));
    }

    private void Put(ClipItem item)
    {
        int old = _items.FindIndex(i => i.Key == item.Key);
        bool pinned = old >= 0 && _items[old].IsPinned;
        if (old >= 0) _items.RemoveAt(old);
        _items.Insert(0, item with { IsPinned = pinned });
        Trim();
        Changed?.Invoke();
    }

    public void Remove(int id) { if (_items.RemoveAll(i => i.Id == id) > 0) Changed?.Invoke(); }

    public void TogglePin(int id)
    {
        int index = _items.FindIndex(i => i.Id == id);
        if (index < 0) return;
        _items[index] = _items[index] with { IsPinned = !_items[index].IsPinned };
        Changed?.Invoke();
    }

    /// <summary>Yang disematkan tetap ada.</summary>
    public void Clear() { if (_items.RemoveAll(i => !i.IsPinned) > 0) Changed?.Invoke(); }

    public IEnumerable<ClipItem> Find(string? query) => _items
        .Where(i => string.IsNullOrWhiteSpace(query) || i.Text.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase))
        .OrderByDescending(i => i.IsPinned);

    /// <summary>Ringkasan satu baris.</summary>
    public static string Preview(string text)
    {
        string line = string.Join(' ', text[..Math.Min(text.Length, 400)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 160 ? line[..160] + "…" : line;
    }

    private bool Trim()
    {
        bool removed = false;
        while (_items.Count > _limit)
        {
            int last = _items.FindLastIndex(i => !i.IsPinned);
            if (last < 0) break;
            _items.RemoveAt(last);
            removed = true;
        }
        for (long total = _items.Sum(Size); total > MaxImageBytes;)
        {
            // Yang paling baru selalu disimpan.
            int last = _items.FindLastIndex(i => i is { IsPinned: false, Image: not null });
            if (last <= 0) break;
            total -= Size(_items[last]);
            _items.RemoveAt(last);
            removed = true;
        }
        return removed;

        static long Size(ClipItem item) => item.Image is { } image ? image.Png.Length + image.Small.Length : 0;
    }
}

/// <summary>Referensi berkas dan folder. Menghapus dari rak tidak pernah menyentuh berkas aslinya.</summary>
public sealed class FileShelf
{
    public List<string> Paths { get; set; } = [];

    /// <returns>Jumlah yang benar-benar baru dan ada di disk.</returns>
    public int Add(IEnumerable<string> paths)
    {
        int added = 0;
        foreach (string raw in paths)
        {
            string path = raw.Trim().Trim('"');
            if (path.Length == 0 || !Path.IsPathFullyQualified(path) || !Path.Exists(path)) continue;
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (Paths.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
            Paths.Insert(0, path);
            added++;
        }
        return added;
    }

    /// <summary>Alamat yang diketik atau ditempel: boleh bertanda kutip, memakai %variabel%, atau berbentuk file:///.</summary>
    /// <returns>Null bila tidak ada di disk.</returns>
    public static string? Resolve(string text)
    {
        text = Environment.ExpandEnvironmentVariables(text.Trim().Trim('"'));
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.IsFile) text = uri.LocalPath;
        return Path.IsPathFullyQualified(text) && Path.Exists(text) ? text : null;
    }

    public void Remove(string path) => Paths.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

    public static string DisplayName(string path) => Path.GetFileName(path) is { Length: > 0 } name ? name : path;
}
