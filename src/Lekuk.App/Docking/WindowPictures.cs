using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Gambar terakhir tiap jendela, dipakai pratinjau Dock dan Stage Manager. Hanya disimpan di memori.</summary>
public sealed class WindowPictures(RunningApps running)
{
    private const int Width = 480;
    private readonly Dictionary<nint, ImageSource> _pictures = [];
    private readonly Dictionary<nint, Task> _taking = [];

    /// <summary>Jendela ini punya gambar baru.</summary>
    public event Action<nint>? Changed;

    public ImageSource? Of(nint window) => _pictures.GetValueOrDefault(window);

    /// <summary>Memotret jendela yang masih terlihat; yang diperkecil tetap memakai gambar lamanya.</summary>
    public Task Take(nint window)
    {
        if (_taking.TryGetValue(window, out var busy)) return busy;
        var task = TakeAsync(window);
        if (!task.IsCompleted) _taking[window] = task;
        return task;
    }

    private async Task TakeAsync(nint window)
    {
        var picture = IconLoader.ToImage(await Task.Run(() => WindowPicture.Read(window, Width)));
        _taking.Remove(window);
        if (picture is null || running.Of(window) is null) return;
        Put(window, picture);
    }

    internal void Put(nint window, ImageSource picture)
    {
        _pictures[window] = picture;
        Changed?.Invoke(window);
    }

    /// <summary>Membuang gambar jendela yang sudah ditutup.</summary>
    public void Prune() { foreach (nint gone in _pictures.Keys.Where(h => running.Of(h) is null).ToList()) _pictures.Remove(gone); }
    public void Clear() => _pictures.Clear();
}
