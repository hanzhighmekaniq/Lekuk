using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.Windows;

namespace Lekuk.App.Ui;

/// <summary>Memuat ikon berkas di luar thread tampilan; berkas jaringan bisa sangat lambat.</summary>
public static class IconLoader
{
    private static readonly ConcurrentDictionary<(string, int), Task<ImageSource?>> Cache = new();
    private static readonly BlockingCollection<Action> Work = [];

    static IconLoader()
    {
        // Beberapa sekaligus, supaya satu berkas jaringan yang lambat tidak menahan ikon lainnya.
        for (int i = 0; i < 3; i++)
        {
            var thread = new Thread(() => { foreach (var job in Work.GetConsumingEnumerable()) job(); }) { IsBackground = true, Name = "Ikon" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }

    public static Task<ImageSource?> GetAsync(string path, int size, bool iconOnly = false)
    {
        if (Cache.Count > 600) Cache.Clear();
        return Cache.GetOrAdd((path + (iconOnly ? "|i" : ""), size), _ =>
        {
            var done = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Work.Add(() =>
            {
                try { done.SetResult(ToImage(ShellIcons.Read(path, size, iconOnly))); }
                catch (Exception) { done.SetResult(null); } // ekstensi shell pihak ketiga bisa melempar galat apa saja
            });
            return done.Task;
        });
    }

    /// <summary>Untuk ikon yang berubah menurut isinya.</summary>
    public static void Forget(string path)
    {
        foreach (var key in Cache.Keys.Where(k => k.Item1 == path || k.Item1 == path + "|i")) Cache.TryRemove(key, out _);
    }

    public static ImageSource? ToImage(IconPixels? pixels)
    {
        if (pixels is null) return null;
        var image = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null, pixels.Data, pixels.Width * 4);
        image.Freeze();
        return image;
    }
}
