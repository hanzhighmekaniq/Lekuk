using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using Lekuk.Core;

namespace Lekuk.App;

public enum UpdateState { Idle, Checking, Current, Available, Downloading, Failed }

/// <summary>Menanyakan versi terbaru ke GitHub sekali sehari, dan memasangnya hanya bila pengguna menekan Perbarui.</summary>
public sealed class UpdateService(AppServices app)
{
    private static readonly TimeSpan Every = TimeSpan.FromDays(1), RetryAfter = TimeSpan.FromHours(1);

    public sealed class Saved
    {
        public DateTimeOffset At { get; set; }
        /// <summary>Versi yang terakhir berjalan, supaya pembaruan yang berhasil bisa dikabarkan.</summary>
        public string Version { get; set; } = "";
    }

    private readonly JsonFile<Saved> _file = new(Path.Combine(app.Folder, "pembaruan.json"));
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    private Saved _saved = new();
    private DateTimeOffset _tried;

    public static Version Version { get; } = typeof(UpdateService).Assembly.GetName().Version is { } v ? new(v.Major, v.Minor, v.Build) : new(0, 0, 0);

    /// <summary>Hanya HanzDeck yang dipasang lewat pemasangnya; yang dijalankan dari folder proyek diarahkan ke halaman unduhan.</summary>
    private static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public UpdateState State { get; private set; }
    public Release? Found { get; private set; }
    /// <summary>Persen unduhan yang sedang berjalan, atau null.</summary>
    public int? Percent { get; private set; }
    public event Action? Changed;

    private string Folder => Path.Combine(app.Folder, "pembaruan");

    /// <summary>LEKUK_PEMBARUAN menunjuk pemasang uji, dan hanya berlaku bersama folder data uji.</summary>
    private static string? TestSetup { get; } = Program.CustomFolder is null ? null : Environment.GetEnvironmentVariable("LEKUK_PEMBARUAN");

    public async void TryTest()
    {
        if (TestSetup is null) return;
        await Task.Delay(4000);
        Found = new(new(99, 0, 0), "", 0, "");
        await InstallAsync();
    }

    public void Start()
    {
        _saved = _file.Load();
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } // sisa pembaruan sebelumnya
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        string now = Version.ToString();
        if (_saved.Version != now)
        {
            if (Version.TryParse(_saved.Version, out var before) && before < Version) app.Alerts.Show(new(T("HanzDeck sudah diperbarui"), T("Sekarang versi {0}.", now), "\uE73E"));
            _saved.Version = now;
            _file.TrySave(_saved);
        }
        _timer.Tick += async (_, _) => await Watch();
        _timer.Start();
    }

    private async Task Watch()
    {
        var now = DateTimeOffset.Now;
        if (!app.Settings.Current.UpdateCheck || State is UpdateState.Checking or UpdateState.Downloading) return;
        // Jam komputer yang pernah salah tidak boleh menghentikan pengecekan selamanya.
        if (now - _saved.At < Every && _saved.At <= now) return;
        if (Found is null)
        {
            if (now - _tried < RetryAfter) return;
            await CheckAsync();
        }
        if (State == UpdateState.Current) Remember();
        // Yang ditemukan saat layar penuh atau mode tenang ditawarkan sesudahnya.
        if (Found is null || app.IsFullscreen || app.Alerts.IsQuiet) return;
        Remember();
        Offer();
    }

    private void Remember()
    {
        _saved.At = DateTimeOffset.Now;
        _file.TrySave(_saved);
    }

    public async Task CheckAsync()
    {
        if (State is UpdateState.Checking or UpdateState.Downloading) return;
        _tried = DateTimeOffset.Now;
        Set(UpdateState.Checking);
        try
        {
            var latest = Release.Parse(await app.Http.GetStringAsync(Release.Latest));
            Found = latest is not null && latest.Version > Version ? latest : null;
            Set(Found is null ? UpdateState.Current : UpdateState.Available);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { Set(Found is null ? UpdateState.Failed : UpdateState.Available); }
    }

    internal void Offer()
    {
        if (Found is not { } release) return;
        app.Alerts.Show(new(T("HanzDeck {0} tersedia", release.Version), T("Unduhannya {0} MB. HanzDeck tertutup sebentar, lalu terbuka lagi sendiri.", Math.Round(release.Size / 1e6)), "\uE896")
        {
            Persistent = true,
            Actions = [new(T("Perbarui"), () => _ = InstallAsync()), new(T("Nanti"), () => { })],
        });
    }

    public async Task InstallAsync()
    {
        if (Found is not { } release || State == UpdateState.Downloading) return;
        if (!IsInstalled) { Shell.Open(Release.Page); return; }
        Set(UpdateState.Downloading);
        app.Alerts.Show(new(T("Mengunduh HanzDeck {0}", release.Version), T("HanzDeck akan tertutup, lalu terbuka lagi sendiri."), "\uE896") { Logged = false });
        try
        {
            string setup = TestSetup ?? await DownloadAsync(release, Folder);
            // Berkasnya ditahan sejak dicocokkan sampai dijalankan, jadi tidak bisa ditukar di antaranya.
            using var hold = await Task.Run(() =>
            {
                var file = new FileStream(setup, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (TestSetup is not null || release.Matches(file)) return file;
                file.Dispose();
                throw new InvalidDataException("Sidik pemasang tidak cocok.");
            });
            // Jendela kemajuannya tampil, tanpa tombol Batal. Catatannya disimpan untuk mencari sebab bila gagal.
            using var run = Process.Start(new ProcessStartInfo(setup) { ArgumentList = { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/NOCANCEL", "/LOG=" + Path.Combine(app.Folder, "pasang.log") }, UseShellExecute = true, WorkingDirectory = Path.GetTempPath() });
            // Pemasangnya menutup HanzDeck. Bila ternyata berhenti lebih dulu, berarti gagal.
            if (run is not null) await run.WaitForExitAsync();
            throw new InvalidOperationException("Pemasang berhenti sebelum selesai.");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Set(UpdateState.Available);
            app.Alerts.Show(new(T("HanzDeck belum bisa diperbarui"), T("Unduhannya terputus atau tidak utuh. Versi yang sekarang tetap jalan."), "\uE783") { Warn = true });
        }
    }

    internal async Task<string> DownloadAsync(Release release, string folder)
    {
        Directory.CreateDirectory(folder);
        string setup = Path.Combine(folder, $"HanzDeck-{release.Version}-setup.exe");
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        using var answer = await app.Http.GetAsync(release.Setup, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        answer.EnsureSuccessStatusCode();
        await using var file = new FileStream(setup, FileMode.Create, FileAccess.Write, FileShare.None);
        await using var stream = await answer.Content.ReadAsStreamAsync(limit.Token);
        long total = answer.Content.Headers.ContentLength ?? release.Size, done = 0;
        var buffer = new byte[81920];
        for (int n; (n = await stream.ReadAsync(buffer, limit.Token)) > 0;)
        {
            await file.WriteAsync(buffer.AsMemory(0, n), limit.Token);
            done += n;
            if (total <= 0 || State != UpdateState.Downloading || (int)Math.Min(100, done * 100 / total) is var percent && percent == Percent) continue;
            Percent = percent;
            Changed?.Invoke();
        }
        return setup;
    }

    /// <summary>Data contoh untuk memeriksa tampilan.</summary>
    internal void Set(Release found) => (Found, State) = (found, UpdateState.Available);
    internal void SetPercent(int? percent) { Percent = percent; Changed?.Invoke(); }

    private void Set(UpdateState state)
    {
        (State, Percent) = (state, null);
        Changed?.Invoke();
    }
}
