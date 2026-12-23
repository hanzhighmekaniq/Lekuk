using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lekuk.Core.Daily;

/// <param name="TimeZone">Nama IANA, misalnya Asia/Jakarta; kosong berarti zona waktu komputer.</param>
public sealed record Place(string Name, double Latitude, double Longitude, string TimeZone = "", double Elevation = 0, string Region = "")
{
    /// <summary>Jarak lurus di permukaan bumi.</summary>
    public double KilometersTo(double latitude, double longitude)
    {
        const double Radian = Math.PI / 180;
        double a = Math.Pow(Math.Sin((latitude - Latitude) * Radian / 2), 2) + Math.Cos(Latitude * Radian) * Math.Cos(latitude * Radian) * Math.Pow(Math.Sin((longitude - Longitude) * Radian / 2), 2);
        return 2 * 6371 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public TimeZoneInfo Zone() => TimeZone.Length > 0 && TimeZoneInfo.TryFindSystemTimeZoneById(TimeZone, out var zone) ? zone : TimeZoneInfo.Local;
}

public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Storm }

public sealed record HourForecast(DateTime Time, double Temperature, Sky Sky, bool IsDay, int? Rain);
public sealed record DayForecast(DateTime Date, double Max, double Min, Sky Sky, int? Rain, DateTime Sunrise, DateTime Sunset);

/// <summary>Semua waktu memakai jam setempat di kotanya.</summary>
public sealed record WeatherReport(DateTimeOffset At, string Place, double Temperature, double FeelsLike, int Humidity, double Wind, Sky Sky, bool IsDay,
    HourForecast[] Hours, DayForecast[] Days, int UtcOffsetSeconds)
{
    public DateTime LocalNow(DateTimeOffset now) => now.UtcDateTime.AddSeconds(UtcOffsetSeconds);

    /// <summary>Mulai jam yang sedang berjalan.</summary>
    public IEnumerable<HourForecast> Upcoming(DateTimeOffset now) => Hours.Where(h => h.Time > LocalNow(now).AddHours(-1));
}

/// <summary>Cuaca dan pencarian kota dari open-meteo.com. Yang dikirim hanya koordinat kota atau nama yang dicari.</summary>
public sealed class OpenMeteo(HttpClient http)
{
    public async Task<WeatherReport> GetAsync(Place place, DateTimeOffset now, CancellationToken cancel = default)
    {
        string url = string.Create(CultureInfo.InvariantCulture, $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:0.###}&longitude={place.Longitude:0.###}")
            + "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day"
            + "&hourly=temperature_2m,weather_code,precipitation_probability,is_day"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset&timezone=auto&forecast_days=7";
        return Read(await http.GetStringAsync(url, cancel), place.Name, now);
    }

    public static WeatherReport Read(string json, string place, DateTimeOffset now)
    {
        var f = JsonSerializer.Deserialize<Forecast>(json) ?? throw new JsonException("Kosong.");
        var hours = f.Hourly.Time.Select((t, i) => new HourForecast(Time(t), f.Hourly.Temperature[i] ?? 0, SkyOf(f.Hourly.Code[i] ?? 0), f.Hourly.IsDay[i] == 1, Round(f.Hourly.Rain?[i]))).ToArray();
        var days = f.Daily.Time.Select((t, i) => new DayForecast(Time(t), f.Daily.Max[i] ?? 0, f.Daily.Min[i] ?? 0, SkyOf(f.Daily.Code[i] ?? 0), Round(f.Daily.Rain?[i]), Time(f.Daily.Sunrise[i]), Time(f.Daily.Sunset[i]))).ToArray();
        var c = f.Current;
        return new(now, place, c.Temperature, c.FeelsLike, (int)Math.Round(c.Humidity), c.Wind, SkyOf((int)c.Code), c.IsDay == 1, hours, days, f.UtcOffset);

        static DateTime Time(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture);
        static int? Round(double? value) => value is { } v ? (int)Math.Round(v) : null;
    }

    public async Task<IReadOnlyList<Place>> FindAsync(string name, string language, CancellationToken cancel = default)
    {
        if (name.Trim().Length < 2) return [];
        string json = await http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name.Trim())}&count=8&language={language}", cancel);
        var found = JsonSerializer.Deserialize<Found>(json)?.Results ?? [];
        return [.. found.Select(p => new Place(p.Name, p.Latitude, p.Longitude, p.TimeZone ?? "", p.Elevation ?? 0,
            string.Join(", ", new[] { p.Region, p.Country }.Where(x => x is { Length: > 0 } && x != p.Name))))];
    }

    /// <summary>Kode cuaca WMO.</summary>
    public static Sky SkyOf(int code) => code switch
    {
        0 or 1 => Sky.Clear,
        2 => Sky.PartlyCloudy,
        3 => Sky.Cloudy,
        45 or 48 => Sky.Fog,
        >= 51 and <= 57 => Sky.Drizzle,
        >= 71 and <= 77 or 85 or 86 => Sky.Snow,
        >= 95 => Sky.Storm,
        >= 60 and <= 82 => Sky.Rain,
        _ => Sky.Cloudy,
    };

    public static string Describe(Sky sky, bool isDay) => sky switch
    {
        Sky.Clear => isDay ? T("Cerah") : T("Langit cerah"),
        Sky.PartlyCloudy => T("Cerah berawan"),
        Sky.Cloudy => T("Berawan"),
        Sky.Fog => T("Berkabut"),
        Sky.Drizzle => T("Gerimis"),
        Sky.Rain => T("Hujan"),
        Sky.Snow => T("Salju"),
        _ => T("Hujan petir"),
    };

    public static string Degrees(double celsius, bool fahrenheit) => $"{Math.Round(fahrenheit ? celsius * 9 / 5 + 32 : celsius)}°";

    private sealed record Forecast(
        [property: JsonPropertyName("utc_offset_seconds")] int UtcOffset,
        [property: JsonPropertyName("current")] Now Current,
        [property: JsonPropertyName("hourly")] Hours Hourly,
        [property: JsonPropertyName("daily")] Days Daily);
    private sealed record Now(
        [property: JsonPropertyName("temperature_2m")] double Temperature, [property: JsonPropertyName("apparent_temperature")] double FeelsLike,
        [property: JsonPropertyName("relative_humidity_2m")] double Humidity, [property: JsonPropertyName("weather_code")] double Code,
        [property: JsonPropertyName("wind_speed_10m")] double Wind, [property: JsonPropertyName("is_day")] double IsDay);
    private sealed record Hours(
        [property: JsonPropertyName("time")] string[] Time, [property: JsonPropertyName("temperature_2m")] double?[] Temperature,
        [property: JsonPropertyName("weather_code")] int?[] Code, [property: JsonPropertyName("precipitation_probability")] double?[]? Rain,
        [property: JsonPropertyName("is_day")] int?[] IsDay);
    private sealed record Days(
        [property: JsonPropertyName("time")] string[] Time, [property: JsonPropertyName("weather_code")] int?[] Code,
        [property: JsonPropertyName("temperature_2m_max")] double?[] Max, [property: JsonPropertyName("temperature_2m_min")] double?[] Min,
        [property: JsonPropertyName("precipitation_probability_max")] double?[]? Rain,
        [property: JsonPropertyName("sunrise")] string[] Sunrise, [property: JsonPropertyName("sunset")] string[] Sunset);
    private sealed record Found([property: JsonPropertyName("results")] City[]? Results);
    private sealed record City(
        [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("latitude")] double Latitude, [property: JsonPropertyName("longitude")] double Longitude,
        [property: JsonPropertyName("elevation")] double? Elevation, [property: JsonPropertyName("timezone")] string? TimeZone,
        [property: JsonPropertyName("country")] string? Country, [property: JsonPropertyName("admin1")] string? Region);
}
