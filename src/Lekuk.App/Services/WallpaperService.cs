using System.IO;
using System.Windows.Media.Imaging;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Desk;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Membuat dan memasang wallpaper. Wallpaper asli pengguna disalin dulu, jadi selalu bisa dipulihkan.</summary>
public sealed class WallpaperService
{
    public static readonly string[] Types = [".jpg", ".jpeg", ".png", ".bmp", ".webp", ".heic", ".tif", ".tiff"];

    public sealed record Original(string Monitor, string Path, string Copy);

    public sealed class Saved
    {
        public Original[] Originals { get; set; } = [];
        public int Position { get; set; } = DesktopWallpaper.Fill;
        /// <summary>Sebelumnya Windows yang mengganti gambarnya: slideshow atau Spotlight.</summary>
        public bool WasManaged { get; set; }
        public string Period { get; set; } = "";
        /// <summary>Daftar gambar terbaru milik pengguna di Pengaturan Windows.</summary>
        public string[] Recent { get; set; } = [];
        /// <summary>Dua nama berkas dipakai bergantian: Windows selalu memuat gambar baru, dan daftar gambar terbarunya tidak penuh oleh Lekuk.</summary>
        public bool Second { get; set; }
    }

    private readonly SettingsService _settings;
    private readonly string _folder;
    private readonly JsonFile<Saved> _file;
    private readonly Lazy<Saved> _saved;
    private DateTime _nextCheck;

    public WallpaperService(SettingsService settings, string folder)
    {
        _settings = settings;
        _folder = Path.Combine(folder, "wallpaper");
        _file = new(Path.Combine(_folder, "asli.json"));
        _saved = new(_file.Load);
    }

    public bool IsBusy { get; private set; }
    public bool CanRestore => _saved.Value.Originals.Length > 0;
    public bool WasManaged => _saved.Value.WasManaged;
    public event Action? Changed;

    /// <summary>Gambar kecil untuk pratinjau. Null bila fotonya tidak bisa dibuka.</summary>
    public Task<BitmapSource?> PreviewAsync(int width, int height)
    {
        var s = _settings.Current.Clone();
        return Painter.Run(() => Paint(s, width, height, height / 1200.0, DateTime.Now) is { } pixels ? Images.FromPixels(pixels, width, height) : null);
    }

    /// <returns>Null bila berhasil, atau penjelasan masalahnya.</returns>
    public async Task<string?> ApplyAsync()
    {
        if (IsBusy) return null;
        IsBusy = true;
        Changed?.Invoke();
        var s = _settings.Current.Clone();
        string? problem;
        try { problem = await Painter.Run(() => Apply(s, DateTime.Now)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { problem = T("Wallpaper tidak bisa dipasang: {0}", ex.Message); }
        IsBusy = false;
        if (problem is null && !_settings.Current.WallpaperOn) _settings.Update(x => x.WallpaperOn = true);
        Changed?.Invoke();
        return problem;
    }

    /// <summary>Mengembalikan wallpaper yang terpasang sebelum Lekuk mengubahnya.</summary>
    public async Task<bool> RestoreAsync()
    {
        if (IsBusy) return false;
        IsBusy = true;
        Changed?.Invoke();
        bool ok = await Task.Run(Restore);
        IsBusy = false;
        if (ok) _settings.Update(x => x.WallpaperOn = false);
        Changed?.Invoke();
        return ok;
    }

    /// <summary>Mengganti gambar saat jam atau harinya berganti.</summary>
    public async void Tick(DateTime now)
    {
        var s = _settings.Current;
        if (!s.WallpaperOn || s.WallpaperRotation == WallpaperRotation.Off || IsBusy || now < _nextCheck) return;
        _nextCheck = now.AddSeconds(20);
        if (WallpaperPlan.Period(now, s.WallpaperRotation) == _saved.Value.Period) return;
        // Pilihan pengguna lewat Pengaturan Windows tidak ditimpa.
        if (!await Task.Run(() => DesktopWallpaper.Read().Any(m => IsOurs(m.Path)))) { _settings.Update(x => x.WallpaperOn = false); return; }
        await ApplyAsync();
    }

    private bool IsOurs(string path) => path.StartsWith(_folder, StringComparison.OrdinalIgnoreCase);

    private string? Apply(AppSettings s, DateTime now)
    {
        var monitors = DesktopWallpaper.Read();
        Directory.CreateDirectory(_folder);
        Backup(monitors);
        var targets = s.WallpaperAllScreens ? monitors : [.. monitors.Where(m => m.IsPrimary)];
        var files = new Dictionary<(int, int), string>();
        _saved.Value.Second = !_saved.Value.Second;
        string name = _saved.Value.Second ? "lekuk-b" : "lekuk-a";
        foreach (var size in targets.Select(m => (m.Width, m.Height)).Distinct())
        {
            if (Paint(s, size.Width, size.Height, size.Height / 1200.0, now) is not { } pixels) return T("Gambarnya tidak bisa dibuka. Pilih gambar lain.");
            string file = files[size] = Path.Combine(_folder, $"{name}-{size.Width}x{size.Height}.jpg");
            var encoder = new JpegBitmapEncoder { QualityLevel = 97 };
            encoder.Frames.Add(BitmapFrame.Create(Images.FromPixels(pixels, size.Width, size.Height)));
            using var stream = File.Create(file);
            encoder.Save(stream);
        }
        DesktopWallpaper.Position = DesktopWallpaper.Fill;
        if (!Set(targets.Select(m => (m.Id, files[(m.Width, m.Height)])), monitors.Count)) return T("Windows menolak mengganti wallpaper. Mungkin dikunci oleh kebijakan perangkat.");
        _saved.Value.Period = WallpaperPlan.Period(now, s.WallpaperRotation);
        _file.TrySave(_saved.Value);
        var used = DesktopWallpaper.Read().Select(m => m.Path).Concat(files.Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string old in Directory.EnumerateFiles(_folder, "lekuk-*.jpg").Where(f => !used.Contains(f)).ToList())
            try { File.Delete(old); } catch (IOException) { } // masih dibaca Windows; dihapus lain kali
        return null;
    }

    // Yang disimpan selalu wallpaper terakhir yang bukan buatan Lekuk.
    private void Backup(IReadOnlyList<MonitorWallpaper> monitors)
    {
        var saved = _saved.Value;
        if (monitors.All(m => IsOurs(m.Path))) return;
        if (!monitors.Any(m => IsOurs(m.Path)))
        {
            (saved.Position, saved.WasManaged) = (DesktopWallpaper.Position, DesktopWallpaper.IsManagedByWindows());
            saved.Recent = [.. DesktopWallpaper.Recent.Where(p => !IsOurs(p))];
        }
        foreach (var m in monitors.Where(m => !IsOurs(m.Path)))
        {
            string copy = "";
            if (File.Exists(m.Path))
            {
                // Windows menimpa berkas sementaranya, dan foto aslinya bisa dipindah, jadi isinya ikut disimpan.
                copy = Path.Combine(_folder, $"asli-{Math.Abs(m.Id.GetHashCode(StringComparison.Ordinal)) % 100000}-{Guid.NewGuid().ToString("N")[..6]}{Path.GetExtension(m.Path)}");
                File.Copy(m.Path, copy, true);
            }
            var before = saved.Originals.FirstOrDefault(o => o.Monitor == m.Id);
            saved.Originals = [.. saved.Originals.Where(o => o.Monitor != m.Id), new(m.Id, m.Path, copy)];
            if (before is { Copy.Length: > 0 }) try { File.Delete(before.Copy); } catch (IOException) { }
        }
        if (!_file.TrySave(saved)) throw new IOException(T("cadangan wallpaper asli gagal disimpan"));
    }

    /// <summary>Saat Lekuk dihapus: wallpaper asli kembali, kecuali pengguna sudah memilih gambar lain.</summary>
    public static void Undo(string folder)
    {
        var service = new WallpaperService(null!, folder);
        if (service.CanRestore && DesktopWallpaper.Read().Any(m => service.IsOurs(m.Path))) service.Restore();
    }

    private bool Restore()
    {
        var saved = _saved.Value;
        if (saved.Originals.Length == 0) return false;
        var monitors = DesktopWallpaper.Read();
        var paths = new List<(string, string)>();
        foreach (var m in monitors)
        {
            var original = saved.Originals.FirstOrDefault(o => o.Monitor == m.Id) ?? saved.Originals[0];
            bool temporary = original.Path.Contains(@"\Microsoft\Windows\Themes\", StringComparison.OrdinalIgnoreCase);
            string path = !temporary && File.Exists(original.Path) ? original.Path : original.Copy;
            paths.Add((m.Id, path));
        }
        bool ok = Set(paths, monitors.Count);
        DesktopWallpaper.Position = saved.Position;
        if (saved.Recent.Length > 0)
        {
            Thread.Sleep(1200); // Windows menambahkan gambar yang baru dipasang ke daftarnya sesaat kemudian
            DesktopWallpaper.Recent = saved.Recent;
        }
        return ok;
    }

    // Bila semua layar memakai gambar yang sama, dipasang sekaligus: hanya dengan cara itu Windows mencatat berkas aslinya, bukan salinannya.
    private static bool Set(IEnumerable<(string Monitor, string Path)> targets, int monitors)
    {
        var all = targets.ToList();
        if (all.Count == monitors && all.Select(t => t.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1) return DesktopWallpaper.Set(null, all[0].Path);
        return all.Aggregate(true, (ok, t) => DesktopWallpaper.Set(t.Monitor, t.Path) && ok);
    }

    private static byte[]? Paint(AppSettings s, int width, int height, double scale, DateTime now)
    {
        string period = WallpaperPlan.Period(now, s.WallpaperRotation);
        var recipe = WallpaperPlan.Recipe(s.WallpaperKind, s.WallpaperPalette, s.WallpaperSeed, s.WallpaperGrain, period);
        if (s.WallpaperKind is WallpaperKind.Gradient or WallpaperKind.Abstract) return WallpaperPainter.Paint(recipe, width, height);

        string? file = Directory.Exists(s.WallpaperImage) ? WallpaperPlan.Photo(Photos(s.WallpaperImage), now, s.WallpaperRotation) : File.Exists(s.WallpaperImage) ? s.WallpaperImage : null;
        if (file is null) return null;
        byte[] pixels;
        try
        {
            var bytes = File.ReadAllBytes(file);
            if (s.WallpaperKind == WallpaperKind.Photo)
            {
                // Foto tegak perlu lebih lebar dari layar supaya bagian yang terpakai tetap tajam.
                if (Images.Decode(bytes, width * 2) is not { } photo) return null;
                pixels = s.WallpaperWhole ? Images.Whole(photo, width, height) : Images.Fill(photo, width, height);
            }
            else
            {
                if (Images.Decode(bytes, Math.Max(16, (int)(s.WallpaperTile * scale))) is not { } tile) return null;
                pixels = WallpaperPainter.Paint(recipe with { Kind = WallpaperKind.Gradient, Grain = 0 }, width, height);
                WallpaperPainter.AddPattern(pixels, width, Images.Pixels(tile), tile.PixelWidth, tile.PixelHeight);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        WallpaperPainter.AddGrain(pixels, width, s.WallpaperGrain, recipe.Seed);
        return pixels;
    }

    private static string[] Photos(string folder)
    {
        try { return [.. Directory.EnumerateFiles(folder).Where(f => Types.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }
}
