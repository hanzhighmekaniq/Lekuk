using Lekuk.Core.Daily;

namespace Lekuk.App;

/// <summary>Catatan yang sama untuk halaman notch, widget, dan dock.</summary>
public sealed class NoteService(Store store)
{
    public NoteBook Book { get; } = new(store);
    public event Action? Changed;

    public T Change<T>(Func<NoteBook, DateTime, T> change)
    {
        var result = change(Book, DateTime.Now);
        Changed?.Invoke();
        return result;
    }
}

/// <summary>Riwayat baterai selama Lekuk berjalan.</summary>
public sealed class BatteryService(Store store)
{
    private readonly PowerLog _log = new(store);
    private DateTime _checked;

    public IReadOnlyList<PowerPoint> History { get => field ??= _log.Read(DateTime.Now); private set; }

    public void Tick(DateTime now, int? percent, bool pluggedIn)
    {
        if (percent is not int p || (now - _checked).Duration() < TimeSpan.FromSeconds(20)) return;
        _checked = now;
        if (_log.Add(p, pluggedIn, now)) History = _log.Read(now);
    }

    /// <summary>Data contoh untuk memeriksa tampilan.</summary>
    public void Set(IReadOnlyList<PowerPoint> points) => History = points;
}
