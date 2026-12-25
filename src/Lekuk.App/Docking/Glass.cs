using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Desk;
using Lekuk.Windows;
using Microsoft.Win32;

namespace Lekuk.App.Docking;

/// <summary>
/// Wallpaper yang diburamkan sebagai latar kaca, seperti bahan Mica di Windows 11. Dihitung sekali tiap wallpaper berganti,
/// jadi tidak membebani kartu grafis saat Dock bergerak.
/// </summary>
public sealed class Glass : IDisposable
{
    private const int Width = 360;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromSeconds(1.2) };
    private readonly Dictionary<string, Task<ImageSource?>> _made = [];

    public Glass()
    {
        // Windows mengabarkan pergantian wallpaper beberapa kali; cukup dihitung sekali setelah tenang.
        _settle.Tick += (_, _) => { _settle.Stop(); _made.Clear(); Changed?.Invoke(); };
        SystemEvents.UserPreferenceChanged += OnPreference;
    }

    public event Action? Changed;

    /// <summary>Gambar pengganti wallpaper pengguna untuk pemeriksa tampilan.</summary>
    internal static BitmapSource? Sample { get; set; }

    /// <param name="blur">0 sampai 100.</param>
    public Task<ImageSource?> GetAsync(MonitorBounds monitor, int blur)
    {
        string key = $"{Sample?.GetHashCode()}|{monitor.Device}|{monitor.Width}x{monitor.Height}|{blur}";
        if (_made.TryGetValue(key, out var made)) return made;
        if (_made.Count > 12) _made.Clear();
        return _made[key] = Painter.Run(() => Create(monitor, blur));
    }

    private static ImageSource? Create(MonitorBounds monitor, int blur)
    {
        try
        {
            int height = Math.Max(1, Width * monitor.Height / monitor.Width);
            byte[] pixels;
            var all = Sample is null ? DesktopWallpaper.Read() : [];
            var wallpaper = all.FirstOrDefault(m => m.Left == monitor.Left && m.Top == monitor.Top) ?? all.FirstOrDefault();
            if (Sample is { } sample) pixels = Images.Fill(sample, Width, height);
            else if (wallpaper is { Path.Length: > 0 } && File.Exists(wallpaper.Path) && Images.DecodeFile(wallpaper.Path, Width * 2) is { } image) pixels = Images.Fill(image, Width, height);
            else
            {
                var (r, g, b) = DesktopWallpaper.Background;
                pixels = [.. Enumerable.Range(0, Width * height).SelectMany(_ => new byte[] { b, g, r, 255 })];
            }
            Blur.Soften(pixels, Width, height, (int)Math.Round(blur * 0.16));
            return Images.FromPixels(pixels, Width, height);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private void OnPreference(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.Desktop or UserPreferenceCategory.General)) return;
        _settle.Dispatcher.BeginInvoke(() => { _settle.Stop(); _settle.Start(); });
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreference;
}
