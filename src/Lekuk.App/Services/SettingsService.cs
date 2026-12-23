using System.Windows.Threading;
using Lekuk.Core;

namespace Lekuk.App;

/// <summary>Pengaturan aktif. Perubahan langsung berlaku dan disimpan sesaat kemudian.</summary>
public sealed class SettingsService
{
    private readonly SettingsStore _store;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(400) };

    public SettingsService(string path)
    {
        _store = new(path);
        Current = _store.Load();
        _save.Tick += async (_, _) => await SaveAsync();
    }

    private Task<bool> _pending = Task.FromResult(true);

    public AppSettings Current { get; private set; }
    public bool SaveFailed { get; private set; }

    public event Action? Changed;
    public event Action? Saved;

    public void Update(Action<AppSettings> change)
    {
        change(Current);
        Commit();
    }

    public void Reset()
    {
        Current = new();
        Commit();
    }

    /// <summary>Menuntaskan penyimpanan yang tertunda sebelum aplikasi keluar.</summary>
    public void Flush()
    {
        if (_save.IsEnabled) _ = SaveAsync();
        _pending.Wait();
    }

    // Di latar belakang: penulisan pertama bisa memakan sekitar 100 ms dan membuat animasi tersendat.
    private async Task SaveAsync()
    {
        _save.Stop();
        var snapshot = Current.Clone();
        var task = _pending = _pending.ContinueWith(_ => _store.TrySave(snapshot), TaskScheduler.Default);
        SaveFailed = !await task;
        Saved?.Invoke();
    }

    private void Commit()
    {
        Current.Normalize();
        _save.Stop();
        _save.Start();
        Changed?.Invoke();
    }
}
