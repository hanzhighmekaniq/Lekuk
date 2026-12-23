namespace Lekuk.Core.Docking;

/// <summary>Urutan terakhir dipakai, yang terbaru lebih dulu.</summary>
public sealed class Recency<T> where T : notnull
{
    private readonly List<T> _items = [];

    public IReadOnlyList<T> Items => _items;

    public void Touch(T item)
    {
        _items.Remove(item);
        _items.Insert(0, item);
    }

    /// <summary>Membuang yang sudah tidak ada dan menambahkan yang baru di belakang.</summary>
    public void Keep(IReadOnlyCollection<T> existing)
    {
        _items.RemoveAll(i => !existing.Contains(i));
        foreach (var item in existing) if (!_items.Contains(item)) _items.Add(item);
    }
}
