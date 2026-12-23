using System.IO;
using System.Net.Http;
using System.Text.Json;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App;

public enum WeatherState { NoPlace, Loading, Ready, Offline }

/// <summary>Mengambil cuaca hanya bila ada tampilan yang memintanya dan datanya sudah lama.</summary>
public sealed class WeatherService
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30), RetryAfter = TimeSpan.FromMinutes(3);

    public sealed class Saved { public Place? Place { get; set; } public WeatherReport? Report { get; set; } }

    private readonly SettingsService _settings;
    private readonly OpenMeteo _source;
    private readonly JsonFile<Saved> _file;
    private Place? _place;
    private DateTimeOffset _tried;
    private bool _busy;

    public WeatherService(SettingsService settings, HttpClient http, string folder)
    {
        (_settings, _source) = (settings, new(http));
        _file = new(Path.Combine(folder, "cuaca.json"));
        var saved = _file.Load();
        if (saved.Place is not null && saved.Place == Wanted) (_place, Report) = (saved.Place, saved.Report);
        settings.Changed += () => { if (Wanted != _place) { _tried = default; Changed?.Invoke(); } };
    }

    public OpenMeteo Source => _source;
    public WeatherReport? Report { get; private set; }
    public WeatherState State => Wanted is null ? WeatherState.NoPlace : Report is not null ? WeatherState.Ready : _busy ? WeatherState.Loading : _tried == default ? WeatherState.Loading : WeatherState.Offline;
    public event Action? Changed;

    private Place? Wanted => _settings.Current.WeatherPlace ?? _settings.Current.Place;

    /// <summary>Dipanggil tampilan yang membutuhkan cuaca; aman dipanggil sering.</summary>
    public async void Ensure(bool force = false)
    {
        var place = Wanted;
        if (place != _place) (_place, Report) = (place, null);
        if (place is null || _busy) return;
        var now = DateTimeOffset.Now;
        if (!force && (now - Report?.At < Fresh || now - _tried < RetryAfter)) return;
        (_busy, _tried) = (true, now);
        Changed?.Invoke();
        try
        {
            var report = await _source.GetAsync(place, now);
            if (place == Wanted)
            {
                Report = report;
                var saved = new Saved { Place = place, Report = report };
                _ = Task.Run(() => _file.TrySave(saved));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { }
        _busy = false;
        Changed?.Invoke();
        if (place != Wanted) Ensure();
    }

    /// <summary>Data yang sudah terlalu lama ditandai, bukan disembunyikan.</summary>
    public bool IsStale(DateTimeOffset now) => Report is { } r && now - r.At > TimeSpan.FromHours(2);

    /// <summary>Untuk pratinjau tampilan.</summary>
    public void Set(WeatherReport report)
    {
        (_place, Report) = (Wanted, report);
        Changed?.Invoke();
    }
}
