using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Shelf;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Riwayat salinan dan rak berkas.</summary>
public sealed class ShelfService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly JsonFile<FileShelf> _file;
    private readonly DispatcherTimer _read = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer _copied = new() { Interval = TimeSpan.FromSeconds(1.6) };
    private HwndSource? _window;
    private int _attempts;

    public ShelfService(SettingsService settings, string folder)
    {
        _settings = settings;
        _file = new(Path.Combine(folder, "rak.json"));
        Files = settings.Current.ShelfStartEmpty ? new() : _file.Load();
        History.Limit = settings.Current.ClipboardLimit;
        History.Changed += () => Changed?.Invoke();
        settings.Changed += () =>
        {
            if (History.Limit != settings.Current.ClipboardLimit) History.Limit = settings.Current.ClipboardLimit;
        };
        _read.Tick += (_, _) => ReadClipboard();
        _copied.Tick += (_, _) => { _copied.Stop(); JustCopied = null; Changed?.Invoke(); };
    }

    public ClipboardHistory History { get; } = new();
    public FileShelf Files { get; }
    /// <summary><see cref="ClipItem.Key"/> dari yang baru saja disalin dari Lekuk, untuk tanda "Disalin" sesaat.</summary>
    public string? JustCopied { get; private set; }
    public event Action? Changed;

    public void Start()
    {
        _window = new(new HwndSourceParameters("LekukClipboard") { ParentWindow = -3 }); // jendela khusus pesan
        _window.AddHook((nint hwnd, int message, nint w, nint l, ref bool handled) =>
        {
            if (message == ClipboardListener.Message && _settings.Current.ClipboardEnabled)
            {
                _attempts = 0;
                _read.Stop();
                _read.Start();
            }
            return 0;
        });
        ClipboardListener.Add(_window.Handle);
    }

    public int AddFiles(IEnumerable<string> paths)
    {
        int added = Files.Add(paths);
        if (added > 0) SaveFiles();
        return added;
    }

    public void RemoveFile(string path) { Files.Remove(path); SaveFiles(); }
    public void ClearFiles() { Files.Paths.Clear(); SaveFiles(); }

    /// <summary>Menambahkan berkas yang disalin di Explorer, atau alamat berkas dalam teks clipboard.</summary>
    /// <summary>Teks di clipboard, atau null.</summary>
    public string? ReadText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (System.Runtime.InteropServices.COMException) { return null; } // clipboard sedang dipakai aplikasi lain
    }

    public int AddFromClipboard()
    {
        try
        {
            if (Clipboard.ContainsFileDropList()) return AddFiles(Clipboard.GetFileDropList().Cast<string>());
            return Clipboard.ContainsText() ? AddFiles(Clipboard.GetText().Split('\n')) : 0;
        }
        catch (COMException) { return 0; }
    }

    public bool Copy(string text)
    {
        try { Clipboard.SetDataObject(text, true); }
        catch (COMException) { return false; } // sedang dipakai aplikasi lain
        return Copied(text);
    }

    public bool Copy(ClipItem item)
    {
        if (item.Image is not { } image) return Copy(item.Text);
        if (Images.Decode(image.Png, image.Width) is not { } picture) return false;
        try { Clipboard.SetImage(picture); }
        catch (COMException) { return false; }
        return Copied(item.Key);
    }

    private bool Copied(string key)
    {
        JustCopied = key;
        _copied.Stop();
        _copied.Start();
        Changed?.Invoke();
        return true;
    }

    private void SaveFiles()
    {
        _file.TrySave(Files);
        Changed?.Invoke();
    }

    private async void ReadClipboard()
    {
        _read.Stop();
        try
        {
            if (Clipboard.GetDataObject() is not { } data || IsSecret(data)) return;
            if (data.GetDataPresent(DataFormats.UnicodeText))
            {
                if (data.GetData(DataFormats.UnicodeText) is string text) History.Add(text, DateTimeOffset.Now);
                return;
            }
            // Berkas gambar yang disalin di Explorer tetap berkas, bukan gambar.
            if (!_settings.Current.ClipboardImages || !data.GetDataPresent(DataFormats.Bitmap) || data.GetDataPresent(DataFormats.FileDrop)) return;
            if (Clipboard.GetImage() is { } picture && await ClipPicture.MakeAsync(picture) is { } image) History.Add(image, DateTimeOffset.Now);
        }
        catch (Exception ex) when (ex is COMException or OutOfMemoryException or ArgumentException or NotSupportedException or IOException or InvalidOperationException)
        {
            // Aplikasi yang menyalin kadang belum melepas clipboard.
            if (ex is COMException && ++_attempts < 6) _read.Start();
        }
    }

    private static bool IsSecret(IDataObject data)
    {
        if (ClipboardListener.SecretFormats.Any(data.GetDataPresent)) return true;
        return data.GetDataPresent(ClipboardListener.HistoryFormat)
            && data.GetData(ClipboardListener.HistoryFormat) is MemoryStream { Length: >= 4 } value
            && new BinaryReader(value).ReadInt32() == 0;
    }

    public void Dispose()
    {
        if (_window is null) return;
        ClipboardListener.Remove(_window.Handle);
        _window.Dispose();
    }
}
