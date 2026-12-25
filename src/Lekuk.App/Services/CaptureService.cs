using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

public sealed class CaptureService(SettingsService settings, AlertService alerts, ShelfService shelf)
{
    private readonly List<CaptureOverlay> _overlays = [];
    private bool _busy;

    /// <summary>Menerjemahkan teks yang dibaca dari layar.</summary>
    public Action<string> Translate { get; init; } = _ => { };

    public string Folder => settings.Current.CaptureFolder.Length > 0 ? settings.Current.CaptureFolder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");

    /// <summary>Seluruh monitor tempat mouse berada.</summary>
    public async Task FullAsync()
    {
        if (await GrabAsync() is not { } image) return;
        var m = DisplayInfo.AtCursor();
        await FinishAsync(image, new(m.Left, m.Top, m.Width, m.Height));
    }

    /// <summary>Membekukan layar lalu membiarkan pengguna memilih area atau jendela.</summary>
    public Task AreaAsync() => ChooseAsync(null, FinishAsync);

    /// <summary>Membaca tulisan di area pilihan, misalnya dari gambar atau video, lalu menyalinnya.</summary>
    /// <param name="use">Menerima teksnya; null berarti disalin ke clipboard.</param>
    public Task TextAsync(Action<string>? use = null) => ChooseAsync(T("Seret area yang ada tulisannya. Esc untuk batal."), (image, area) => ReadAsync(image, area, use));

    private async Task ChooseAsync(string? hint, Func<ScreenImage, ScreenRect, Task> finish)
    {
        if (_overlays.Count > 0) return;
        var windows = ScreenCapture.Windows();
        if (await GrabAsync() is not { } image) return;
        nint previous = OverlayWindow.Foreground();
        foreach (var m in DisplayInfo.All())
        {
            var area = new ScreenRect(m.Left, m.Top, m.Width, m.Height);
            _overlays.Add(new(Crop(image, area), area, windows, async chosen =>
            {
                foreach (var overlay in _overlays) overlay.Close();
                _overlays.Clear();
                OverlayWindow.Activate(previous);
                if (chosen is { } rect) await finish(image, rect);
            }, hint));
        }
        foreach (var overlay in _overlays) overlay.Show();
        _overlays[0].Activate();
    }

    private async Task<ScreenImage?> GrabAsync()
    {
        if (_busy) return null;
        _busy = true;
        // Tangkapan layar lebih berguna tanpa notch, seperti pada laptop yang notch-nya memang fisik.
        var own = settings.Current.CaptureShowsNotch ? [] : Application.Current.Windows.Cast<Window>()
            .Where(w => w is NotchWindow or FloatingLyrics && w.IsVisible).Select(w => new WindowInteropHelper(w).Handle).ToList();
        // Panel Pusat Kontrol yang sedang masuk lagi setelah ubin tangkapannya diklik.
        own.AddRange(Application.Current.Windows.OfType<Docking.ShadeWindow>().Where(w => w is { IsVisible: true, IsOpen: false }).Select(w => new WindowInteropHelper(w).Handle));
        try
        {
            foreach (nint window in own) ScreenCapture.SetHidden(window, true);
            if (own.Count > 0) await Task.Delay(70); // menunggu Windows menggambar ulang layar tanpanya
            var image = await Task.Run(ScreenCapture.Grab);
            if (image is null) alerts.Show(new(T("Layar tidak bisa ditangkap"), T("Windows menolak permintaannya. Coba lagi."), "\uE783"));
            return image;
        }
        finally
        {
            foreach (nint window in own) ScreenCapture.SetHidden(window, false);
            _busy = false;
        }
    }

    public static BitmapSource Crop(ScreenImage image, ScreenRect area)
    {
        int left = Math.Clamp(area.Left - image.Bounds.Left, 0, image.Bounds.Width), top = Math.Clamp(area.Top - image.Bounds.Top, 0, image.Bounds.Height);
        int width = Math.Min(area.Width, image.Bounds.Width - left), height = Math.Min(area.Height, image.Bounds.Height - top);
        int stride = image.Bounds.Width * 4;
        var part = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, image.Pixels.AsSpan(top * stride + left * 4, (height - 1) * stride + width * 4).ToArray(), stride);
        part.Freeze();
        return part;
    }

    private async Task FinishAsync(ScreenImage image, ScreenRect area)
    {
        if (area.Width < 1 || area.Height < 1) return;
        var picture = await Painter.Run(() => Crop(image, area));
        var s = settings.Current;
        bool copied = s.CaptureCopy && await CopyAsync(picture);
        string? file = null, error = null;
        if (s.CaptureSave || !copied)
        {
            string path = Path.Combine(Folder, T("Tangkapan") + $" {DateTime.Now:yyyy-MM-dd HHmmss}.png");
            try { file = await Painter.Run(() => Save(picture, path)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { error = ex.Message; }
        }
        string size = L.Fixed($"{area.Width} × {area.Height}");
        alerts.Show(new(error is not null && !copied ? T("Tangkapan layar gagal disimpan") : copied && file is not null ? T("Tangkapan layar disalin dan disimpan") : copied ? T("Tangkapan layar disalin") : T("Tangkapan layar disimpan"),
            error ?? size, "\uE722")
        {
            Sound = AlertSound.None,
            Picture = picture,
            Actions = file is null ? [] :
            [
                new(T("Buka"), () => Shell.Open(file)), new(T("Lihat di folder"), () => Shell.Open("explorer.exe", $"/select,\"{file}\"")), new(T("Taruh di rak"), () => shelf.AddFiles([file])),
            ],
        });
    }

    private async Task ReadAsync(ScreenImage image, ScreenRect area, Action<string>? use)
    {
        if (area.Width < 1 || area.Height < 1) return;
        string text = "";
        try
        {
            if (ScreenText.IsMissing)
            {
                alerts.Show(new(T("Pengenal teks Windows belum terpasang"), T("Tambahkan paket bahasa di Pengaturan Windows, lalu coba lagi."), "\uE783") { Logged = false, Actions = [new(T("Buka"), () => Shell.Open("ms-settings:regionlanguage"))] });
                return;
            }
            var (pixels, width, height) = await Painter.Run(() =>
            {
                // Tulisan kecil jauh lebih mudah dikenali setelah diperbesar.
                BitmapSource part = Crop(image, area);
                double most = ScreenText.LongestSide / (double)Math.Max(area.Width, area.Height), scale = Math.Min(most, area.Height < 60 ? 3 : area.Height < 1000 ? 2 : 1);
                if (scale != 1) part = new TransformedBitmap(part, new ScaleTransform(scale, scale));
                return (Images.Pixels(part), part.PixelWidth, part.PixelHeight);
            });
            text = (await ScreenText.ReadAsync(pixels, width, height)).Trim();
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException) { }
        if (text.Length > 0 && use is not null) { use(text); return; }
        bool copied = text.Length > 0 && shelf.Copy(text);
        string first = text.ReplaceLineEndings(" ");
        alerts.Show(new(text.Length == 0 ? T("Tidak ada tulisan yang terbaca") : copied ? T("Teks disalin") : T("Clipboard sedang dipakai aplikasi lain"),
            text.Length == 0 ? T("Coba pilih area yang lebih dekat ke tulisannya.") : first.Length > 140 ? first[..140] + "…" : first, "\uE8C8")
        {
            Sound = AlertSound.None, Logged = false,
            Actions = text.Length == 0 ? [] : [new(T("Terjemahkan"), () => Translate(text))],
        });
    }

    private static async Task<bool> CopyAsync(BitmapSource picture)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try { Clipboard.SetImage(picture); return true; }
            catch (COMException) { await Task.Delay(60); } // clipboard sedang dipakai aplikasi lain
        }
        return false;
    }

    private static string Save(BitmapSource picture, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
