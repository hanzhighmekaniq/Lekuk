using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Daftar aplikasi terpasang, dibaca di latar belakang. Yang diberikan selalu daftar terakhir, lalu diperbarui diam-diam bila sudah lama.</summary>
public sealed class AppsService
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);
    private Task<IReadOnlyList<InstalledApp>>? _list;
    private DateTime _readAt;

    /// <summary>Daftar contoh untuk pemeriksa tampilan.</summary>
    internal void Use(IReadOnlyList<InstalledApp> apps) => (_list, _readAt) = (Task.FromResult(apps), DateTime.UtcNow.AddDays(1));

    /// <summary>Ada aplikasi yang dipasang atau dihapus sejak daftar terakhir dibaca. Datang di thread tampilan.</summary>
    public event Action? Changed;

    public Task<IReadOnlyList<InstalledApp>> GetAsync()
    {
        if (_list is null or { IsFaulted: true }) (_list, _readAt) = (ReadAsync(), DateTime.UtcNow);
        else if (_list.IsCompleted && DateTime.UtcNow - _readAt > Fresh) RenewAsync();
        return _list;
    }

    private async void RenewAsync()
    {
        _readAt = DateTime.UtcNow;
        try
        {
            var next = await ReadAsync();
            if (_list is { IsCompletedSuccessfully: true } && _list.Result.SequenceEqual(next)) return;
            _list = Task.FromResult(next);
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException) { } // daftar lama tetap dipakai
    }

    private static Task<IReadOnlyList<InstalledApp>> ReadAsync() => Docking.StaTask.Run<IReadOnlyList<InstalledApp>>(InstalledApps.List);
}
