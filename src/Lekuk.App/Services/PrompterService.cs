using System.IO;
using System.Windows.Threading;
using Lekuk.Core.Desk;

namespace Lekuk.App;

/// <summary>Naskah prompter, disimpan sebagai berkas teks biasa supaya bisa disunting dengan editor apa pun.</summary>
public sealed class PrompterService : IDisposable
{
    private readonly ShelfService _shelf;
    private readonly string _file;
    private readonly DispatcherTimer _reload = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private FileSystemWatcher? _watcher;

    public PrompterService(ShelfService shelf, string folder)
    {
        _shelf = shelf;
        _file = Path.Combine(folder, "naskah.txt");
        _reload.Tick += (_, _) => { _reload.Stop(); Reload(); };
        Reload();
    }

    public string Text { get; private set; } = "";
    /// <summary>Naskahnya sedang berjalan di layar.</summary>
    public bool IsRunning { get; set; }
    public event Action? Changed;
    /// <summary>Pintasan mulai dan jeda ditekan.</summary>
    public event Action? ToggleRequested;

    public void Toggle() => ToggleRequested?.Invoke();

    /// <returns>Null bila berhasil, atau penjelasan masalahnya.</returns>
    public string? Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Save(ScriptReader.Read(path, stream));
        }
        catch (ScriptException ex)
        {
            return ex.Problem switch
            {
                ScriptProblem.OldWord => T("Format .doc lama belum didukung. Simpan dulu sebagai .docx atau .txt."),
                ScriptProblem.Broken => T("Dokumennya rusak atau dikunci kata sandi."),
                ScriptProblem.Empty => T("Tidak ada teks di berkas ini."),
                _ => T("Jenis berkas ini belum didukung. Pakai .txt, .md, atau .docx."),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return T("Berkasnya tidak bisa dibaca. Mungkin sedang dibuka aplikasi lain."); }
    }

    public string? Paste()
    {
        string text = ScriptReader.Clean(_shelf.ReadText() ?? "");
        return text.Length == 0 ? T("Tidak ada teks di clipboard.") : Save(text);
    }

    public string? Set(string text) => Save(ScriptReader.Clean(text));

    public void Clear() => Save("");

    /// <summary>Membuka naskah di editor teks Windows; perubahannya langsung terbaca saat disimpan.</summary>
    public void Edit()
    {
        if (!File.Exists(_file)) Save("");
        _watcher ??= Watch();
        Shell.Open(_file);
    }

    private FileSystemWatcher Watch()
    {
        var watcher = new FileSystemWatcher(Path.GetDirectoryName(_file)!, Path.GetFileName(_file)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        FileSystemEventHandler changed = (_, _) => _reload.Dispatcher.BeginInvoke(() => { _reload.Stop(); _reload.Start(); });
        watcher.Changed += changed;
        watcher.Created += changed;
        watcher.Renamed += (s, e) => changed(s, e);
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    private string? Save(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, text.Replace("\n", "\r\n"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return T("Naskahnya tidak bisa disimpan."); }
        Text = text;
        Changed?.Invoke();
        return null;
    }

    private void Reload()
    {
        try
        {
            string text = File.Exists(_file) ? ScriptReader.Clean(TextFile.Decode(File.ReadAllBytes(_file))) : "";
            if (text == Text) return;
            Text = text;
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // editor sedang menyimpan; perubahan berikutnya akan terbaca
    }

    public void Dispose() => _watcher?.Dispose();
}
