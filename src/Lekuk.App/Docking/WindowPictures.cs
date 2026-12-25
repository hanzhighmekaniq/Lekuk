using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Windows;

namespace Lekuk.App.Docking;

/// <summary>Gambar terakhir tiap jendela, dipakai pratinjau Dock dan Stage Manager. Hanya disimpan di memori.</summary>
public sealed class WindowPictures(RunningApps running)
{
    // Kartu terlebar 192 DIP. Dua piksel per DIP cukup sampai skala layar 200%.
    internal const int Width = 384;
    private const long Budget = 12 * 1024 * 1024;
    private sealed class Preview(ImageSource image, long bytes)
    {
        public readonly ImageSource Image = image;
        public readonly long Bytes = bytes;
        public long Used;
    }

    private readonly Dictionary<nint, Preview> _pictures = [];
    private readonly SemaphoreSlim _slots = new(2);
    private long _used, _clock;
    private int _generation;
    private readonly Dictionary<nint, Task> _taking = [];

    /// <summary>Gambar ditambahkan, diganti, atau dikeluarkan dari cache.</summary>
    public event Action<nint>? Changed;

    public ImageSource? Of(nint window)
    {
        if (!_pictures.TryGetValue(window, out var preview)) return null;
        preview.Used = ++_clock;
        return preview.Image;
    }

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
        // PrintWindow memerlukan bitmap seukuran jendela, termasuk untuk jendela 4K.
        int generation = _generation;
        await _slots.WaitAsync();
        try
        {
            if (generation != _generation || running.Of(window) is not { } app) return;
            var pixels = await Task.Run(() => WindowPicture.Read(window, Width));
            if (generation != _generation || running.Of(window)?.App != app.App) return;
            if (IconLoader.ToImage(pixels) is { } picture) Put(window, picture);
        }
        finally
        {
            _slots.Release();
            _taking.Remove(window);
        }
    }

    internal void Put(nint window, ImageSource picture)
    {
        long bytes = picture is BitmapSource bitmap ? (long)bitmap.PixelWidth * bitmap.PixelHeight * 4 : 0;
        Remove(window);
        _pictures[window] = new(picture, bytes) { Used = ++_clock };
        _used += bytes;
        while (_used > Budget && _pictures.Count > 1)
        {
            var oldest = _pictures.MinBy(p => p.Value.Used).Key;
            Remove(oldest);
            Changed?.Invoke(oldest);
        }
        Changed?.Invoke(window);
    }

    /// <summary>Membuang gambar jendela yang sudah ditutup.</summary>
    public void Prune()
    {
        foreach (var handle in _pictures.Keys)
            if (running.Of(handle) is null) Remove(handle);
    }

    private void Remove(nint handle)
    {
        if (_pictures.Remove(handle, out var preview)) _used -= preview.Bytes;
    }

    public void Clear()
    {
        _generation++;
        _pictures.Clear();
        _used = 0;
    }
}
