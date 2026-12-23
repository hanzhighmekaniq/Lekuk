using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Daftar aplikasi terpasang, dibaca di latar belakang dan disimpan sebentar.</summary>
public sealed class AppsService
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    private Task<IReadOnlyList<InstalledApp>>? _list;
    private DateTime _readAt;

    /// <summary>Daftar contoh untuk pemeriksa tampilan.</summary>
    internal void Use(IReadOnlyList<InstalledApp> apps) => (_list, _readAt) = (Task.FromResult(apps), DateTime.UtcNow.AddDays(1));

    public Task<IReadOnlyList<InstalledApp>> GetAsync()
    {
        if (_list is not null && !_list.IsFaulted && DateTime.UtcNow - _readAt < Fresh) return _list;
        _readAt = DateTime.UtcNow;
        var done = new TaskCompletionSource<IReadOnlyList<InstalledApp>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(InstalledApps.List()); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true, Name = "Daftar aplikasi" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return _list = done.Task;
    }
}
