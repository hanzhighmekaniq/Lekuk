using System.IO;
using Lekuk.Core.Daily;
using Microsoft.Data.Sqlite;

namespace Lekuk.App;

/// <summary>Cadangan harian yang dibuat sendiri di latar belakang, dan pemulihannya.</summary>
public sealed class BackupService(AppServices app)
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(20), RetryAfter = TimeSpan.FromHours(1);
    // Tidak ikut memperlambat saat baru masuk Windows.
    private DateTime _next = DateTime.Now.AddMinutes(4);

    private string Default => Backups.DefaultFolder(app.Folder);
    public string Folder => app.Settings.Current.BackupFolder is { Length: > 0 } chosen ? chosen : Default;
    public Backup? Last { get; private set; }
    public bool IsBusy { get; private set; }
    /// <summary>Alasan cadangan terakhir gagal, atau null.</summary>
    public string? Problem { get; private set; }
    public event Action? Changed;

    public void Tick(DateTime now)
    {
        if (now < _next || IsBusy || app.IsFullscreen || !app.Settings.Current.BackupOn || app.Data.IsTemporary) return;
        _next = now + CheckEvery;
        _ = DailyAsync(now);
    }

    private async Task DailyAsync(DateTime now)
    {
        // Hanya yang bertanggal hari ini: jam komputer yang pernah salah tidak boleh menghentikan cadangan.
        if ((await FindLastAsync()).Any(b => b.At.Date == now.Date) || await CreateAsync()) return;
        _next = DateTime.Now + RetryAfter;
        if (_told || Last is { } last && now - last.At < TimeSpan.FromDays(3)) return;
        _told = true;
        app.Alerts.Show(new(T("Data belum bisa dicadangkan"), Problem ?? "", "\uE783") { Warn = true, Clicked = () => app.OpenSettings("Umum") });
    }

    private bool _told;

    /// <summary>Foldernya bisa berada di jaringan yang lambat, jadi tidak dibaca di jalur tampilan.</summary>
    public async Task<IReadOnlyList<Backup>> FindLastAsync()
    {
        string folder = Folder, fallback = Default;
        IReadOnlyList<Backup> all = await Task.Run(() => Backups.List(folder).Concat(Backups.List(fallback)).ToArray());
        Last = all.MaxBy(b => b.At);
        Changed?.Invoke();
        return all;
    }

    public async Task<bool> CreateAsync()
    {
        if (IsBusy) return false;
        IsBusy = true;
        Changed?.Invoke();
        app.Settings.Flush();
        (string data, string folder, string fallback) = (app.Folder, Folder, Default);
        (Backup? made, Problem) = await Task.Run(() =>
        {
            foreach (string target in new[] { folder, fallback }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { return Backups.Create(data, target, DateTime.Now) is { } backup ? (backup, (string?)null) : (null, T("Data HanzDeck rusak. Cadangan lama tetap disimpan.")); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or NotSupportedException or ArgumentException) { } // misalnya disk luar yang sedang dilepas
            }
            return (null, T("Foldernya tidak bisa ditulis."));
        });
        Last = made ?? Last;
        IsBusy = false;
        Changed?.Invoke();
        return made is not null;
    }

    /// <summary>Menyiapkan cadangan ini, mencadangkan data sekarang, lalu memulai ulang HanzDeck.</summary>
    /// <returns>Pesan bila tidak jadi; datanya tidak berubah.</returns>
    public async Task<string?> RestoreAsync(string file)
    {
        if (IsBusy) return T("Cadangan lain sedang dibuat. Coba lagi sebentar.");
        string data = app.Folder;
        if (!await Task.Run(() => Backups.Prepare(data, file))) return T("Ini bukan cadangan HanzDeck yang utuh. Tidak ada yang diubah.");
        // Data sekarang ikut dicadangkan, jadi pemulihannya bisa dibatalkan. Yang hanya di memori tidak bisa.
        if (!app.Data.IsTemporary && !await CreateAsync())
        {
            await Task.Run(() => Backups.Discard(data));
            return T("Data sekarang belum bisa dicadangkan, jadi pemulihan dibatalkan. {0}", Problem ?? "");
        }
        app.Restart("Umum");
        return null;
    }
}
