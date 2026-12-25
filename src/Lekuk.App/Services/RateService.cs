using System.IO;
using System.Net.Http;
using System.Text.Json;
using Lekuk.Core;
using Lekuk.Core.Search;

namespace Lekuk.App;

/// <summary>Kurs mata uang, diambil hanya setelah pengguna mengetik konversi dan disimpan selama setengah hari.</summary>
public sealed class RateService
{
    private const string Address = "https://open.er-api.com/v6/latest/USD";
    private static readonly TimeSpan Fresh = TimeSpan.FromHours(12), RetryAfter = TimeSpan.FromMinutes(2);

    public sealed class Saved { public DateTimeOffset Read { get; set; } public CurrencyRates? Rates { get; set; } }

    private readonly SettingsService _settings;
    private readonly HttpClient _http;
    private readonly JsonFile<Saved> _file;
    private Saved _saved;
    private DateTimeOffset _tried;
    private bool _busy;

    public RateService(SettingsService settings, HttpClient http, string folder)
    {
        (_settings, _http, _file) = (settings, http, new(Path.Combine(folder, "kurs.json")));
        _saved = _file.Load();
    }

    public CurrencyRates? Rates => _saved.Rates;
    public bool HasFailed { get; private set; }
    public event Action? Changed;

    public async void Ensure()
    {
        var now = DateTimeOffset.Now;
        if (_busy || !_settings.Current.CurrencyOnline || Rates is not null && now - _saved.Read < Fresh || now - _tried < RetryAfter) return;
        (_busy, _tried) = (true, now);
        try
        {
            var rates = CurrencyRates.Read(await _http.GetStringAsync(Address));
            Set(rates);
            var saved = _saved;
            _ = Task.Run(() => _file.TrySave(saved));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { HasFailed = true; Changed?.Invoke(); }
        finally { _busy = false; }
    }

    internal void Set(CurrencyRates rates)
    {
        (_saved, HasFailed) = (new() { Read = DateTimeOffset.Now, Rates = rates }, false);
        Changed?.Invoke();
    }
}
