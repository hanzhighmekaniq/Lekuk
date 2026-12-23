using System.IO;
using System.Windows.Media;
using Lekuk.Core;
using Lekuk.Core.Daily;

namespace Lekuk.App;

/// <summary>Jadwal salat atau jadwal ibadah kustom, beserta pengingatnya.</summary>
public sealed class PrayerService
{
    private readonly SettingsService _settings;
    private readonly AlertService _alerts;
    private readonly MediaService _media;
    private DateTimeOffset _checked = DateTimeOffset.Now;
    private MediaPlayer? _player;
    private bool _pausedMusic;
    private (DateOnly Day, string Key, IReadOnlyList<WorshipTime> Times) _cache;

    public PrayerService(SettingsService settings, AlertService alerts, MediaService media)
    {
        (_settings, _alerts, _media) = (settings, alerts, media);
        settings.Changed += () => Changed?.Invoke();
    }

    public event Action? Changed;

    public bool IsReady => _settings.Current is { Worship: WorshipMode.Custom } or { Place: not null };

    /// <summary>Jam sekarang di kota jadwal ini.</summary>
    public DateTimeOffset Now => _settings.Current is { Worship: WorshipMode.Prayer, Place: { } place } ? TimeZoneInfo.ConvertTime(DateTimeOffset.Now, place.Zone()) : DateTimeOffset.Now;

    public IReadOnlyList<WorshipTime> Day(DateOnly day)
    {
        var s = _settings.Current;
        string key = $"{s.Worship}|{s.Place}|{s.PrayerMethod}|{s.HanafiAsr}|{string.Join(',', s.PrayerCorrections)}|{string.Join(',', s.CustomTimes.AsEnumerable())}|{Culture}";
        if (_cache.Day == day && _cache.Key == key) return _cache.Times;
        IReadOnlyList<WorshipTime> times = s.Worship == WorshipMode.Custom ? PrayerTimes.Custom(day, s.CustomTimes)
            : s.Place is { } place ? PrayerTimes.Day(day, place, s.PrayerMethod, s.HanafiAsr, s.PrayerCorrections) : [];
        if (day == DateOnly.FromDateTime(Now.DateTime)) _cache = (day, key, times);
        return times;
    }

    public WorshipTime? Next(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(Now.DateTime);
        return Day(today).Concat(Day(today.AddDays(1))).FirstOrDefault(t => t.Alerts && t.At > now);
    }

    public WorshipTime? Previous(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(Now.DateTime);
        return Day(today.AddDays(-1)).Concat(Day(today)).LastOrDefault(t => t.Alerts && t.At <= now);
    }

    public void Tick(DateTimeOffset now)
    {
        var from = _checked;
        _checked = now;
        var s = _settings.Current;
        // Lewat dari lima menit, misalnya karena laptop tidur, pengingatnya tidak lagi berguna.
        if (!s.PrayerAlerts || !IsReady || now - from > TimeSpan.FromMinutes(5)) return;
        foreach (var time in Day(DateOnly.FromDateTime(Now.DateTime)).Where(t => t.Alerts))
        {
            if (s.PrayerEarlyMinutes > 0 && Crossed(time.At.AddMinutes(-s.PrayerEarlyMinutes)))
                _alerts.Show(new(T("{0} menit lagi {1}", s.PrayerEarlyMinutes, time.Name), Clock(time.At), "\uE823"));
            if (Crossed(time.At)) Announce(time);
        }

        bool Crossed(DateTimeOffset at) => at > from && at <= now;
    }

    public void Announce(WorshipTime time)
    {
        var s = _settings.Current;
        bool file = s.PrayerSound == PrayerSound.File && File.Exists(s.PrayerSoundFile);
        _alerts.Show(new(T("Waktunya {0}", time.Name), s.Place is { } p && s.Worship == WorshipMode.Prayer ? $"{Clock(time.At)}  ·  {p.Name}" : Clock(time.At), "\uE823")
        {
            Sound = s.PrayerSound == PrayerSound.Tone ? null : AlertSound.None,
            Persistent = file,
            Actions = file ? [new(T("Hentikan suara"), StopSound)] : [],
        });
        if (file && !_alerts.IsQuiet) PlayFile(s.PrayerSoundFile, s.PrayerVolume / 100.0, s.PrayerPauseMusic);
    }

    private void PlayFile(string path, double volume, bool pauseMusic)
    {
        StopSound();
        _pausedMusic = pauseMusic && _media.Current is { IsPlaying: true };
        if (_pausedMusic) _ = _media.Pause();
        _player = new MediaPlayer { Volume = volume };
        _player.MediaEnded += (_, _) => StopSound();
        _player.MediaFailed += (_, _) => StopSound();
        _player.Open(new Uri(path));
        _player.Play();
    }

    public void StopSound()
    {
        _player?.Close();
        _player = null;
        if (_pausedMusic) _ = _media.Play();
        _pausedMusic = false;
    }

    public static string Clock(DateTimeOffset at) => at.ToString("HH.mm", Culture);

    /// <summary>"1 jam 12 menit", "8 menit".</summary>
    public static string Left(TimeSpan t)
    {
        int minutes = (int)Math.Ceiling(t.TotalMinutes);
        return minutes >= 60 ? minutes % 60 == 0 ? T("{0} jam", minutes / 60) : T("{0} jam {1} menit", minutes / 60, minutes % 60) : T("{0} menit", minutes);
    }
}
