using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace Lekuk.Core.Daily;

public sealed record Backup(string Path, DateTime At, long Size);

/// <summary>
/// Cadangan harian: satu berkas ZIP berisi catatan, tugas, keuangan, pengingat, dan pengaturan. Kunci rahasia seperti API key ada di
/// Windows Credential Manager, jadi tidak ikut.
/// </summary>
public static class Backups
{
    /// <summary>Cadangan yang disimpan; yang lebih tua dihapus.</summary>
    public const int Keep = 14;
    private const string Prefix = "HanzDeck ", Stamp = "yyyy-MM-dd HHmmss", Data = "data.db", Calendars = "kalender", Waiting = "pulihkan", Ready = "siap";
    private static readonly string[] Files = ["pengaturan.json", "pengingat.json", "rak.json", "waktu.json"];
    /// <summary>Batas saat membuka cadangan, supaya berkas yang dibuat-buat tidak memenuhi disk.</summary>
    private const long Largest = 1024L * 1024 * 1024;

    public static string DefaultFolder(string data) => Path.Combine(data, "cadangan");

    /// <summary>Terbaru lebih dulu. Hanya berkas yang namanya dibuat HanzDeck yang dihitung.</summary>
    public static IReadOnlyList<Backup> List(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return [];
            return [.. new DirectoryInfo(folder).EnumerateFiles(Prefix + "*.zip").Select(f => (File: f, At: TimeOf(f.Name))).Where(x => x.At is not null)
                .Select(x => new Backup(x.File.FullName, x.At!.Value, x.File.Length)).OrderByDescending(b => b.At)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static DateTime? TimeOf(string name) => name.StartsWith(Prefix, StringComparison.Ordinal)
        && DateTime.TryParseExact(Path.GetFileNameWithoutExtension(name)[Prefix.Length..], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null;

    /// <summary>Membuat cadangan baru, lalu membuang yang paling tua. Aman dijalankan di latar belakang selagi datanya dipakai.</summary>
    /// <returns>Null bila datanya sendiri sudah rusak; cadangan lama tidak disentuh.</returns>
    /// <exception cref="IOException">Foldernya tidak bisa ditulis.</exception>
    public static Backup? Create(string data, string folder, DateTime now)
    {
        Directory.CreateDirectory(folder);
        string copy = Path.Combine(data, "cadangan-sementara.db"), file = Path.Combine(folder, Prefix + now.ToString(Stamp, CultureInfo.InvariantCulture) + ".zip"), temp = file + ".tmp";
        try
        {
            bool hasData = File.Exists(Path.Combine(data, Data));
            if (hasData && !Store.Copy(Path.Combine(data, Data), copy)) return null;
            using (var stream = new FileStream(temp, FileMode.Create))
            {
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    if (hasData) Add(zip, copy, Data);
                    foreach (string name in Files) Add(zip, Path.Combine(data, name), name);
                    string calendars = Path.Combine(data, Calendars);
                    if (Directory.Exists(calendars)) foreach (string ics in Directory.EnumerateFiles(calendars, "*.ics")) Add(zip, ics, Calendars + "/" + Path.GetFileName(ics));
                }
                stream.Flush(true);
            }
            File.Move(temp, file, true);
        }
        finally
        {
            Try(() => Store.Remove(copy));
            Try(() => File.Delete(temp));
        }
        foreach (var old in List(folder).Skip(Keep)) Try(() => File.Delete(old.Path));
        return new(file, TimeOf(Path.GetFileName(file))!.Value, new FileInfo(file).Length);

        static void Add(ZipArchive zip, string path, string name)
        {
            if (!File.Exists(path)) return;
            using var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var to = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            from.CopyTo(to);
        }
    }

    /// <summary>Mengambil datanya saja dari cadangan terbaru yang masih utuh, untuk mengganti data yang rusak.</summary>
    public static bool Rescue(string target, params string[] folders)
    {
        string taken = target + ".ambil";
        foreach (var backup in folders.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(List).OrderByDescending(b => b.At))
        {
            try
            {
                bool found;
                using (var zip = ZipFile.OpenRead(backup.Path)) found = zip.GetEntry(Data) is { } entry && Extract(entry, taken);
                if (found && Store.Copy(taken, target)) return true;
                Store.Remove(target);
            }
            catch (Exception ex) when (IsTrouble(ex)) { Try(() => Store.Remove(target)); }
            finally { Try(() => Store.Remove(taken)); }
        }
        return false;
    }

    /// <summary>
    /// Membuka cadangan ke folder tunggu. Datanya sedang dipakai, jadi baru ditukar oleh <see cref="Apply"/> saat HanzDeck dimulai lagi.
    /// </summary>
    /// <returns>Salah bila berkasnya bukan cadangan HanzDeck yang utuh; tidak ada yang berubah.</returns>
    public static bool Prepare(string data, string file)
    {
        string waiting = Path.Combine(data, Waiting), raw = Path.Combine(waiting, "asal.db");
        try
        {
            if (Directory.Exists(waiting)) Directory.Delete(waiting, true);
            Directory.CreateDirectory(Path.Combine(waiting, Calendars));
            using (var zip = ZipFile.OpenRead(file))
            {
                if (zip.GetEntry(Data) is not { } entry || !Extract(entry, raw)) return Cancel();
                // Hanya nama yang dikenal yang diambil, jadi berkasnya tidak bisa menulis ke tempat lain.
                foreach (string name in Files) if (zip.GetEntry(name) is { } known && !Extract(known, Path.Combine(waiting, name))) return Cancel();
                foreach (var ics in zip.Entries.Where(e => e.Name.EndsWith(".ics", StringComparison.OrdinalIgnoreCase) && e.FullName == Calendars + "/" + e.Name && e.Name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0))
                    if (!Extract(ics, Path.Combine(waiting, Calendars, ics.Name))) return Cancel();
            }
            if (!Store.Copy(raw, Path.Combine(waiting, Data))) return Cancel();
            Store.Remove(raw);
            File.WriteAllText(Path.Combine(waiting, Ready), "");
            return true;
        }
        catch (Exception ex) when (IsTrouble(ex)) { return Cancel(); }

        bool Cancel()
        {
            Try(() => Directory.Delete(waiting, true));
            return false;
        }
    }

    /// <summary>Menukar data dengan cadangan yang sudah disiapkan. Dipanggil sebelum datanya dibuka.</summary>
    /// <returns>Benar bila ada yang dipulihkan.</returns>
    public static bool Apply(string data)
    {
        string waiting = Path.Combine(data, Waiting), ready = Path.Combine(waiting, Ready);
        if (!Directory.Exists(waiting)) return false;
        try
        {
            if (!File.Exists(ready)) { Directory.Delete(waiting, true); return false; } // penyiapannya terhenti di tengah
            // Tandanya dihapus paling akhir: bila penukarannya terhenti, saat dibuka lagi diulang dari awal.
            foreach (string name in Files) if (File.Exists(Path.Combine(waiting, name))) File.Copy(Path.Combine(waiting, name), Path.Combine(data, name), true);
            Directory.CreateDirectory(Path.Combine(data, Calendars));
            foreach (string ics in Directory.EnumerateFiles(Path.Combine(waiting, Calendars))) File.Copy(ics, Path.Combine(data, Calendars, Path.GetFileName(ics)), true);
            string target = Path.Combine(data, Data);
            Store.Remove(target);
            File.Copy(Path.Combine(waiting, Data), target);
            File.Delete(ready);
            Try(() => Directory.Delete(waiting, true));
            return true;
        }
        catch (Exception ex) when (IsTrouble(ex)) { return false; } // dicoba lagi saat dibuka berikutnya
    }

    /// <summary>Membatalkan yang sudah disiapkan.</summary>
    public static void Discard(string data) => Try(() => Directory.Delete(Path.Combine(data, Waiting), true));

    private static bool Extract(ZipArchiveEntry entry, string path)
    {
        using var from = entry.Open();
        using var to = new FileStream(path, FileMode.Create);
        var buffer = new byte[81920];
        long total = 0;
        for (int n; (n = from.Read(buffer)) > 0;)
        {
            // Ukuran yang tertulis di ZIP bisa bohong, jadi yang dihitung isi yang sebenarnya.
            if ((total += n) > Largest) return false;
            to.Write(buffer, 0, n);
        }
        return true;
    }

    private static bool IsTrouble(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException or SqliteException or NotSupportedException or ArgumentException;

    private static void Try(Action step)
    {
        try { step(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
