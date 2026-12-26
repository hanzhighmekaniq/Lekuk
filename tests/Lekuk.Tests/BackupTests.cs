using System.IO.Compression;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Microsoft.Data.Sqlite;

namespace Lekuk.Tests;

public sealed class BackupTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 24, 14, 5, 0);
    private readonly string _data = Directory.CreateTempSubdirectory("lekuk-cadangan-").FullName;

    private string Db => Path.Combine(_data, "data.db");
    private string Folder => Backups.DefaultFolder(_data);

    public void Dispose() => Directory.Delete(_data, true);

    private void Write(string note) { using var store = new Store(Db); new NoteBook(store).Add(note, Now); }
    private string[] Notes() { using var store = new Store(Db); return [.. store.Read("SELECT text FROM note ORDER BY id", r => r.GetString(0))]; }

    [Fact]
    public void Cadangan_dibuat_selagi_datanya_dipakai()
    {
        using var store = new Store(Db);
        new NoteBook(store).Add("Belum dipindah dari WAL", Now);
        File.WriteAllText(Path.Combine(_data, "pengaturan.json"), "{}");
        var backup = Backups.Create(_data, Folder, Now)!;
        Assert.Equal(Now, backup.At);
        Assert.Equal(backup, Assert.Single(Backups.List(Folder)));
        using var zip = ZipFile.OpenRead(backup.Path);
        Assert.Equal(["data.db", "pengaturan.json"], zip.Entries.Select(e => e.FullName).Order());
        Assert.Empty(Directory.EnumerateFiles(_data, "cadangan-sementara*"));
        Assert.Empty(Directory.EnumerateFiles(Folder, "*.tmp"));
    }

    [Fact]
    public void Yang_tertua_dibuang_dan_berkas_orang_lain_tidak_disentuh()
    {
        Write("isi");
        Directory.CreateDirectory(Folder);
        string mine = Path.Combine(Folder, "HanzDeck foto liburan.zip");
        File.WriteAllText(mine, "bukan cadangan");
        for (int i = 0; i < Backups.Keep + 3; i++) Backups.Create(_data, Folder, Now.AddDays(i));
        var list = Backups.List(Folder);
        Assert.Equal((Backups.Keep, Now.AddDays(Backups.Keep + 2), Now.AddDays(3)), (list.Count, list[0].At, list[^1].At));
        Assert.True(File.Exists(mine));
    }

    [Fact]
    public void Dipulihkan_saat_dibuka_lagi_dan_hanya_bila_utuh()
    {
        Write("sebelum");
        File.WriteAllText(Path.Combine(_data, "pengingat.json"), "lama");
        var backup = Backups.Create(_data, Folder, Now)!;
        Write("sesudah");
        File.WriteAllText(Path.Combine(_data, "pengingat.json"), "baru");

        string bad = Path.Combine(_data, "rusak.zip");
        File.WriteAllText(bad, "bukan zip");
        Assert.False(Backups.Prepare(_data, bad));
        Assert.False(Backups.Prepare(_data, Path.Combine(_data, "tidak ada.zip")));
        Assert.False(Backups.Apply(_data));
        Assert.Equal(["sebelum", "sesudah"], Notes());

        Assert.True(Backups.Prepare(_data, backup.Path));
        Assert.Equal(["sebelum", "sesudah"], Notes()); // belum ditukar
        Assert.True(Backups.Apply(_data));
        Assert.Equal(["sebelum"], Notes());
        Assert.Equal("lama", File.ReadAllText(Path.Combine(_data, "pengingat.json")));
        Assert.False(Backups.Apply(_data)); // hanya sekali
        Assert.False(Directory.Exists(Path.Combine(_data, "pulihkan")));
    }

    [Fact]
    public void Isi_cadangan_tidak_bisa_menulis_ke_luar_foldernya()
    {
        Write("isi");
        var backup = Backups.Create(_data, Folder, Now)!;
        using (var zip = ZipFile.Open(backup.Path, ZipArchiveMode.Update))
            foreach (string name in new[] { "../jahat.txt", "kalender/../../jahat.ics", "program.exe" })
            {
                using var entry = new StreamWriter(zip.CreateEntry(name).Open());
                entry.Write("x");
            }
        Assert.True(Backups.Prepare(_data, backup.Path));
        Assert.True(Backups.Apply(_data));
        Assert.False(File.Exists(Path.Combine(_data, "..", "jahat.txt")));
        Assert.Empty(Directory.EnumerateFiles(_data, "jahat*", SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(_data, "program.exe")));
    }

    [Fact]
    public void Data_yang_rusak_diganti_cadangan_terakhir_yang_masih_utuh()
    {
        Write("lama");
        Backups.Create(_data, Folder, Now);
        Write("baru");
        Backups.Create(_data, Folder, Now.AddDays(1));
        File.WriteAllText(Backups.Create(_data, Folder, Now.AddDays(2))!.Path, "cadangan ini rusak");
        File.WriteAllText(Db, new string('x', 5000));
        File.WriteAllText(Db + "-wal", "sisa");
        using (var store = new Store(Db, () => Backups.Rescue(Db, Folder, Folder)))
        {
            Assert.Equal((true, false, false), (store.IsRescued, store.IsReset, store.IsTemporary));
            Assert.Equal(["lama", "baru"], store.Read("SELECT text FROM note ORDER BY id", r => r.GetString(0)));
        }
        Assert.True(File.Exists(Db + ".rusak"));
        Assert.Null(Record(() => Backups.Create(_data, Folder, Now.AddDays(3))));
    }

    [Fact]
    public void Tanpa_cadangan_dimulai_dari_kosong_dan_data_rusak_tidak_dicadangkan()
    {
        Directory.CreateDirectory(_data);
        File.WriteAllText(Db, new string('x', 5000));
        Assert.Null(Backups.Create(_data, Folder, Now));
        Assert.Empty(Backups.List(Folder));
        using var store = new Store(Db, () => Backups.Rescue(Db, Folder));
        Assert.Equal((false, true, false), (store.IsRescued, store.IsReset, store.IsTemporary));
        store.Insert("INSERT INTO note(text, updated) VALUES('bisa ditulis', '')");
    }

    [Fact]
    public void Data_yang_tidak_bisa_dibuka_tidak_menghentikan_aplikasi()
    {
        Write("aman");
        using (var hold = new FileStream(Db, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        using (var store = new Store(Db, patience: 2))
        {
            Assert.True(store.IsTemporary);
            new NoteBook(store).Add("sementara", Now);
        }
        Assert.Equal(["aman"], Notes());
    }

    [Fact]
    public void Gagal_menyimpan_dikabarkan()
    {
        using var store = new Store(Db);
        int failed = 0;
        store.Failed += () => failed++;
        store.Run("PRAGMA query_only=1");
        Assert.Throws<SqliteException>(() => store.Insert("INSERT INTO note(text, updated) VALUES('x', '')"));
        Assert.Equal(1, failed);
    }

    [Fact]
    public void Jeda_coba_lagi_makin_panjang_sampai_batasnya()
    {
        var usual = TimeSpan.FromMinutes(30);
        Assert.Equal([30, 1, 2, 4, 8, 16, 30, 30], Enumerable.Range(0, 8).Select(n => (int)Backoff.After(n, usual).TotalMinutes));
    }

    [Theory]
    [InlineData("2026-12-24 23:54:59", 0, "")]
    [InlineData("2026-12-24 23:55:00", 10, "Tahajud lebih awal")]
    [InlineData("2026-12-25 00:05:00", 10, "Tahajud")]
    [InlineData("2026-12-25 12:00:00", 10, "Doa siang")]
    [InlineData("2026-12-25 11:50:00", 10, "Doa siang lebih awal")]
    [InlineData("2026-12-25 11:50:00", 0, "")]
    public void Pengingat_awal_melewati_tengah_malam(string at, int early, string expected)
    {
        CustomTime[] times = [new("Tahajud", new TimeOnly(0, 5)), new("Doa siang", new TimeOnly(12, 0))];
        var local = DateTime.Parse(at, System.Globalization.CultureInfo.InvariantCulture);
        DateTimeOffset now = new(local);
        var due = PrayerTimes.Due(day => PrayerTimes.Custom(day, times), local, now.AddSeconds(-1), now, early);
        Assert.Equal(expected, string.Join(", ", due.Select(d => d.Time.Name + (d.Early ? " lebih awal" : ""))));
    }

    private static Exception? Record(Action step) => Xunit.Record.Exception(step);
}
