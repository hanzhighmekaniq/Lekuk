using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>
/// Kalender dari berkas .ics dan langganan iCalendar. Alamat langganan bisa membuka isi kalender pribadi,
/// jadi disimpan di Credential Manager, bukan di berkas pengaturan.
/// </summary>
public sealed class CalendarService
{
    public const int MaxSources = 8;

    private const int MaxBytes = 20 * 1024 * 1024;
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(30);
    // Urutan warna yang sudah diperiksa untuk mata buta warna, versi latar gelap dan terang.
    private static readonly Brush[] Dark = Brushes("#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b", "#0aac23", "#9887ef", "#eb6263");
    private static readonly Brush[] Light = Brushes("#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647");

    private readonly SettingsService _settings;
    private readonly AlertService _alerts;
    private readonly HttpClient _http;
    private readonly Secrets _secrets;
    private readonly string _folder;
    private readonly Dictionary<string, string> _status = [];
    private readonly Dictionary<string, string> _tags = [];
    private List<AgendaItem> _items = [];
    private Task _work = Task.CompletedTask;
    private DateTime _from = DateTime.Today.AddDays(-45), _to = DateTime.Today.AddDays(75), _day = DateTime.Today, _checked = DateTime.Now, _next;
    private int _failures;
    private bool _refreshing;
    private CalendarSource[] _known = [];
    private int _version;

    public CalendarService(SettingsService settings, AlertService alerts, HttpClient http, Secrets secrets, string folder)
    {
        (_settings, _alerts, _http, _secrets, _folder) = (settings, alerts, http, secrets, Path.Combine(folder, "kalender"));
        settings.Changed += () => { if (!ReferenceEquals(_known, settings.Current.Calendars)) Recompute(); };
        Recompute();
    }

    public event Action? Changed;

    public static Brush Color(CalendarSource source) => (Theme.IsLight ? Light : Dark)[source.Color % MaxSources];

    public IEnumerable<AgendaItem> On(DateTime day) => _items.Where(i => i.IsOn(day));

    public string Status(CalendarSource source) => _status.GetValueOrDefault(source.Id) ?? (source.IsFile ? T("Berkas impor") : T("Belum diperbarui"));

    /// <summary>Memperluas rentang yang dibaca saat pengguna membuka bulan lain.</summary>
    public void Ensure(DateTime from, DateTime to)
    {
        if (from >= _from && to <= _to) return;
        (_from, _to) = (from < _from ? from.AddDays(-31) : _from, to > _to ? to.AddDays(31) : _to);
        Recompute();
    }

    /// <returns>Pesan kesalahan, atau null bila berhasil.</returns>
    public async Task<string?> SubscribeAsync(string address, string? name = null)
    {
        address = address.Trim();
        if (address.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) address = "https://" + address[9..];
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return T("Alamatnya harus diawali https:// atau webcal://");
        if (_settings.Current.Calendars.Length >= MaxSources) return T("Paling banyak {0} kalender.", MaxSources);
        var (text, error) = await DownloadAsync(uri, null);
        if (text is null) return error;
        var source = NewSource(name ?? IcsReader.Name(text) ?? uri.Host, false);
        if (!_secrets.Write(SecretName(source.Id), address)) return T("Alamatnya tidak bisa disimpan di Windows.");
        return Add(source, text);
    }

    public string? Import(string path)
    {
        try
        {
            if (_settings.Current.Calendars.Length >= MaxSources) return T("Paling banyak {0} kalender.", MaxSources);
            if (new FileInfo(path).Length > MaxBytes) return T("Berkasnya terlalu besar.");
            string text = File.ReadAllText(path);
            if (!IcsReader.LooksValid(text)) return T("Berkas ini bukan kalender iCalendar.");
            return Add(NewSource(IcsReader.Name(text) ?? Path.GetFileNameWithoutExtension(path), true), text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
    }

    public void Remove(CalendarSource source)
    {
        _secrets.Delete(SecretName(source.Id));
        try { File.Delete(FileOf(source.Id)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _settings.Update(s => s.Calendars = [.. s.Calendars.Where(c => c.Id != source.Id)]);
    }

    public void Tick(DateTime now)
    {
        if (_day != now.Date)
        {
            _day = now.Date;
            Ensure(_day.AddDays(-7), _day.AddDays(45));
            Changed?.Invoke();
        }
        if (now >= _next && !_refreshing && _settings.Current.Calendars.Any(c => c is { IsFile: false, Enabled: true })) _ = RefreshAsync();

        var from = _checked;
        _checked = now;
        int early = _settings.Current.EventAlertMinutes;
        if (early == 0 || now - from > TimeSpan.FromMinutes(5)) return;
        foreach (var item in _items.Where(i => !i.AllDay && i.Start.AddMinutes(-early) > from && i.Start.AddMinutes(-early) <= now))
            _alerts.Show(new(item.Title, T("Mulai pukul {0}", TaskText.Clock(item.Start)) + (item.Location.Length > 0 ? $"  ·  {item.Location}" : ""), "\uE787")
            {
                Persistent = true,
                Actions = AppSettings.IsWebUrl(item.Link) ? [new(T("Buka tautan"), () => Shell.Open(item.Link))]
                    : AppSettings.IsWebUrl(item.Location) ? [new(T("Buka tautan"), () => Shell.Open(item.Location))] : [],
            });
    }

    public async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        bool changed = false, failed = false;
        try
        {
            foreach (var source in _settings.Current.Calendars.Where(c => c is { IsFile: false, Enabled: true }))
            {
                if (_secrets.Read(SecretName(source.Id)) is not { } address || !Uri.TryCreate(address, UriKind.Absolute, out var uri))
                {
                    _status[source.Id] = T("Alamatnya hilang. Hapus lalu tambahkan lagi.");
                    continue;
                }
                var (text, error) = await DownloadAsync(uri, source.Id);
                failed |= error is not null;
                _status[source.Id] = error ?? T("Diperbarui {0}", TaskText.Clock(DateTime.Now));
                if (text is null) continue;
                await Task.Run(() => TryWrite(source.Id, text));
                changed = true;
            }
        }
        finally
        {
            // Saat baru masuk Windows internetnya sering belum siap, jadi yang gagal dicoba lagi lebih cepat, lalu makin jarang.
            _failures = failed ? _failures + 1 : 0;
            _next = DateTime.Now + Backoff.After(_failures, RefreshEvery);
            _refreshing = false;
        }
        if (changed) Recompute();
        else Changed?.Invoke();
    }

    // Isi null tanpa galat berarti kalendernya tidak berubah.
    private async Task<(string? Text, string? Error)> DownloadAsync(Uri uri, string? id)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (id is not null && _tags.TryGetValue(id, out string? tag)) request.Headers.TryAddWithoutValidation("If-None-Match", tag);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode == HttpStatusCode.NotModified) return (null, null);
            if (!response.IsSuccessStatusCode) return (null, T("Server menjawab {0}. Periksa alamatnya.", (int)response.StatusCode));
            using var stream = await response.Content.ReadAsStreamAsync();
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            for (int n; (n = await stream.ReadAsync(buffer)) > 0;)
            {
                memory.Write(buffer, 0, n);
                if (memory.Length > MaxBytes) return (null, T("Kalendernya terlalu besar."));
            }
            string text = Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
            if (!IcsReader.LooksValid(text)) return (null, T("Alamat ini tidak berisi kalender iCalendar."));
            if (id is not null && response.Headers.ETag is { } found) _tags[id] = found.ToString();
            return (text, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { return (null, T("Tidak bisa terhubung.")); }
    }

    private CalendarSource NewSource(string name, bool isFile)
    {
        var used = _settings.Current.Calendars.Select(c => c.Color).ToHashSet();
        return new(Guid.NewGuid().ToString("N")[..12], name, isFile, Enumerable.Range(0, MaxSources).First(i => !used.Contains(i)));
    }

    private string? Add(CalendarSource source, string text)
    {
        if (!TryWrite(source.Id, text)) return T("Kalender tidak bisa disimpan di komputer ini.");
        if (!source.IsFile) _status[source.Id] = T("Diperbarui {0}", TaskText.Clock(DateTime.Now));
        _settings.Update(s => s.Calendars = [.. s.Calendars, source]);
        return null;
    }

    private bool TryWrite(string id, string text)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(FileOf(id) + ".tmp", text);
            File.Move(FileOf(id) + ".tmp", FileOf(id), true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Recompute()
    {
        _known = _settings.Current.Calendars;
        var sources = _known.Where(c => c.Enabled).ToList();
        var (from, to, version) = (_from, _to, ++_version);
        var ui = TaskScheduler.FromCurrentSynchronizationContext();
        _work = _work.ContinueWith(_ => sources.SelectMany(s => ReadFile(s, from, to)).OrderBy(i => i.Start).ToList(), TaskScheduler.Default)
            .ContinueWith(t =>
            {
                if (version != _version || t.IsFaulted) return;
                _items = t.Result;
                Changed?.Invoke();
            }, ui);
    }

    private IReadOnlyList<AgendaItem> ReadFile(CalendarSource source, DateTime from, DateTime to)
    {
        try { return File.Exists(FileOf(source.Id)) ? IcsReader.Read(File.ReadAllText(FileOf(source.Id)), source.Id, from, to) : []; }
        catch (Exception) { return []; } // isi dari luar; berkas rusak tidak boleh menjatuhkan aplikasi
    }

    private string FileOf(string id) => Path.Combine(_folder, id + ".ics");
    private static string SecretName(string id) => "kalender/" + id;
    private static Brush[] Brushes(params string[] colors) => [.. colors.Select(c => { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; })];
}
