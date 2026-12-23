using System.IO;
using System.Media;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Jadwal salat atau jadwal ibadah kustom, beserta pengingatnya.</summary>
public sealed class PrayerService
{
    private readonly SettingsService _settings;
    private readonly AlertService _alerts;
    private readonly MediaService _media;
    private DateTimeOffset _checked = DateTimeOffset.Now;
    private readonly DispatcherTimer _limit = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MediaPlayer? _player;
    private bool _pausedMusic;
    private int _call;
    private (DateOnly Day, string Key, IReadOnlyList<WorshipTime> Times) _cache;

    public PrayerService(SettingsService settings, AlertService alerts, MediaService media)
    {
        (_settings, _alerts, _media) = (settings, alerts, media);
        settings.Changed += () => Changed?.Invoke();
        _limit.Tick += (_, _) => FadeOut();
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
        if (!s.PrayerAlerts && s.PrayerEarlyMinutes == 0 || !IsReady || now - from > TimeSpan.FromMinutes(5)) return;
        foreach (var time in Day(DateOnly.FromDateTime(Now.DateTime)).Where(t => t.Alerts))
        {
            if (s.PrayerEarlyMinutes > 0 && Crossed(time.At.AddMinutes(-s.PrayerEarlyMinutes))) Warn(time);
            if (s.PrayerAlerts && Crossed(time.At)) Announce(time);
        }

        bool Crossed(DateTimeOffset at) => at > from && at <= now;
    }

    private void Warn(WorshipTime time)
    {
        var s = _settings.Current;
        string text = T("{0} menit lagi {1}", s.PrayerEarlyMinutes, time.Name);
        bool silent = s.PrayerSound == PrayerSound.None;
        _alerts.Show(new(text, Clock(time.At), "\uE823") { Sound = silent ? AlertSound.None : null });
        Speak(text, !silent);
    }

    public void Announce(WorshipTime time)
    {
        var s = _settings.Current;
        bool file = s.PrayerSound is PrayerSound.File or PrayerSound.Takbir && File.Exists(s.PrayerSoundFile);
        _alerts.Show(new(T("Waktunya {0}", time.Name), s.Place is { } p && s.Worship == WorshipMode.Prayer ? $"{Clock(time.At)}  ·  {p.Name}" : Clock(time.At), "\uE823")
        {
            Sound = s.PrayerSound == PrayerSound.Tone ? null : AlertSound.None,
            Persistent = file,
            Actions = file ? [new(T("Hentikan suara"), StopSound)] : [],
        });
        Speak(T("Waktunya {0}", time.Name), s.PrayerSound == PrayerSound.Tone, file ? PlayFile : null);
    }

    /// <summary>Mengucapkan pengingatnya bila diminta, lalu memutar suara berikutnya.</summary>
    /// <param name="afterTone">Ada nada yang sedang berbunyi, jadi tunggu sampai selesai.</param>
    private async void Speak(string text, bool afterTone, Action? then = null)
    {
        StopSound();
        if (_alerts.IsQuiet) return;
        int call = _call;
        if (_settings.Current.PrayerVoice)
        {
            if (afterTone) await Task.Delay(1100);
            try
            {
                var wave = await Speech.SayAsync(text, Culture.TwoLetterISOLanguageName, _settings.Current.PrayerVolume / 100.0);
                if (call != _call) return; // sudah dihentikan pengguna
                await Task.Run(() => { using var player = new SoundPlayer(new MemoryStream(wave)); player.PlaySync(); });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or FileNotFoundException) { } // tidak ada suara atau perangkat keluaran
        }
        if (call == _call) then?.Invoke();
    }

    private void PlayFile()
    {
        var (path, volume, pauseMusic) = (_settings.Current.PrayerSoundFile, _settings.Current.PrayerVolume / 100.0, _settings.Current.PrayerPauseMusic);
        _pausedMusic = pauseMusic && _media.Current is { IsPlaying: true };
        if (_pausedMusic) _ = _media.Pause();
        _player = new MediaPlayer { Volume = volume };
        _player.MediaEnded += (_, _) => StopSound();
        _player.MediaFailed += (_, _) => StopSound();
        _player.Open(new Uri(path));
        _player.Play();
        _limit.IsEnabled = _settings.Current.PrayerSound == PrayerSound.Takbir;
    }

    // Takbir hanya awal berkasnya; dua detik terakhirnya dikecilkan supaya tidak terpotong tiba-tiba.
    private void FadeOut()
    {
        double left = _settings.Current.PrayerTakbirSeconds - (_player?.Position.TotalSeconds ?? double.MaxValue);
        if (_player is null || left <= 0) StopSound();
        else if (left < 2) _player.Volume = _settings.Current.PrayerVolume / 100.0 * left / 2;
    }

    public void StopSound()
    {
        _call++;
        _limit.Stop();
        _player?.Close();
        _player = null;
        if (_pausedMusic) _ = _media.Play();
        _pausedMusic = false;
    }

    public static string Clock(DateTimeOffset at) => L.Clock(at.DateTime);

    /// <summary>"1 jam 12 menit", "8 menit".</summary>
    public static string Left(TimeSpan t)
    {
        int minutes = (int)Math.Ceiling(t.TotalMinutes);
        return minutes >= 60 ? minutes % 60 == 0 ? T("{0} jam", minutes / 60) : T("{0} jam {1} menit", minutes / 60, minutes % 60) : T("{0} menit", minutes);
    }
}
