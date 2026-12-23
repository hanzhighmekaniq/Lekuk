namespace Lekuk.Core.Daily;

public sealed record Note(long Id, string Text, DateTime Updated)
{
    /// <summary>Baris pertama yang berisi, sebagai judul.</summary>
    public string Title => Text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
}

/// <summary>Catatan lokal yang sama untuk halaman notch, widget, dan dock.</summary>
public sealed class NoteBook(Store store)
{
    private List<Note>? _items;

    /// <summary>Yang terakhir diubah lebih dulu.</summary>
    public IReadOnlyList<Note> Items => _items ??= store.Read("SELECT id, text, updated FROM note ORDER BY updated DESC, id DESC", r => new Note(r.GetInt64(0), r.GetString(1), Store.Time(r, 2)));

    public Note? Find(long id) => Items.FirstOrDefault(n => n.Id == id);

    public long Add(string text, DateTime now)
    {
        _items = null;
        return store.Insert("INSERT INTO note(text, updated) VALUES($text, $now)", ("$text", text), ("$now", now));
    }

    /// <returns>Salah bila isinya sama atau catatannya sudah dihapus.</returns>
    public bool Update(long id, string text, DateTime now)
    {
        if (Find(id) is not { } note || note.Text == text) return false;
        store.Run("UPDATE note SET text=$text, updated=$now WHERE id=$id", ("$text", text), ("$now", now), ("$id", id));
        _items = null;
        return true;
    }

    public void Delete(long id)
    {
        store.Run("DELETE FROM note WHERE id=$id", ("$id", id));
        _items = null;
    }

    /// <summary>Mengembalikan catatan yang baru dihapus, dengan nomor yang sama supaya widgetnya tetap terhubung.</summary>
    public void Restore(Note n)
    {
        store.Run("INSERT OR IGNORE INTO note(id, text, updated) VALUES($id, $text, $at)", ("$id", n.Id), ("$text", n.Text), ("$at", n.Updated));
        _items = null;
    }
}

public readonly record struct PowerPoint(DateTime At, int Percent, bool PluggedIn);

/// <summary>Riwayat baterai selama aplikasi berjalan, disimpan sehari terakhir.</summary>
public sealed class PowerLog(Store store)
{
    public static readonly TimeSpan Kept = TimeSpan.FromHours(24);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);
    private PowerPoint? _last;
    private bool _loaded;

    /// <returns>Benar bila ada titik baru.</returns>
    public bool Add(int percent, bool pluggedIn, DateTime now)
    {
        if (!_loaded) (_last, _loaded) = (Read(now) is [.., var newest] ? newest : null, true);
        // Dicatat berkala, dan langsung saat pengisi daya dipasang atau dilepas.
        if (_last is { } last && last.PluggedIn == pluggedIn && now - last.At < Interval && now >= last.At) return false;
        _last = new(now, percent, pluggedIn);
        store.Run("DELETE FROM power WHERE at < $old", ("$old", now - Kept));
        store.Insert("INSERT INTO power(at, percent, plugged) VALUES($at, $percent, $plugged)", ("$at", now), ("$percent", percent), ("$plugged", pluggedIn ? 1 : 0));
        return true;
    }

    public IReadOnlyList<PowerPoint> Read(DateTime now) =>
        store.Read("SELECT at, percent, plugged FROM power WHERE at >= $from ORDER BY at", r => new PowerPoint(Store.Time(r, 0), r.GetInt32(1), r.GetInt32(2) != 0), ("$from", now - Kept));
}
