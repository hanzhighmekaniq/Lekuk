using System.IO;
using System.Media;
using System.Windows.Threading;
using Lekuk.Core;

namespace Lekuk.App;

public sealed record AlertAction(string Label, Action Run);

public sealed record Alert(string Title, string Body = "", string Icon = "\uEA8F")
{
    public IReadOnlyList<AlertAction> Actions { get; init; } = [];
    /// <summary>Null berarti nada pilihan pengguna.</summary>
    public AlertSound? Sound { get; init; }
    /// <summary>Tetap tampil sampai ditanggapi, misalnya pengingat penting.</summary>
    public bool Persistent { get; init; }
    public string? ImagePath { get; init; }
    /// <summary>Nadanya diulang selama pesan belum ditanggapi.</summary>
    public bool RepeatSound { get; init; }
}

/// <summary>Satu pintu untuk semua peringatan, supaya mode tenang dan suara berlaku seragam.</summary>
public sealed class AlertService(SettingsService settings)
{
    private readonly List<(DateTime At, Alert Alert)> _today = [];
    private readonly DispatcherTimer _repeat = new() { Interval = TimeSpan.FromSeconds(6) };
    private SoundPlayer? _player;
    private int _repeats;

    public event Action<Alert>? Raised;

    /// <summary>Peringatan hari ini, terbaru lebih dulu.</summary>
    public IReadOnlyList<(DateTime At, Alert Alert)> Today
    {
        get
        {
            _today.RemoveAll(x => x.At.Date != DateTime.Today);
            return _today;
        }
    }

    public bool IsQuiet => settings.Current.QuietMode;

    public void Show(Alert alert)
    {
        _today.Insert(0, (DateTime.Now, alert));
        if (_today.Count > 100) _today.RemoveAt(100);
        if (IsQuiet) return;
        Play(alert.Sound ?? settings.Current.AlertSound);
        if (alert.RepeatSound) StartRepeating();
        Raised?.Invoke(alert);
    }

    /// <summary>Pesan sudah ditanggapi atau hilang sendiri.</summary>
    public void Finished() => _repeat.Stop();

    private void StartRepeating()
    {
        _repeats = 0;
        _repeat.Tick -= Again;
        _repeat.Tick += Again;
        _repeat.Start();

        void Again(object? sender, EventArgs e)
        {
            if (++_repeats >= 5 || IsQuiet) _repeat.Stop();
            Play(settings.Current.AlertSound);
        }
    }

    public void Play(AlertSound sound)
    {
        int volume = settings.Current.AlertVolume;
        if (sound == AlertSound.None || volume == 0) return;
        Task.Run(() =>
        {
            try
            {
                var player = new SoundPlayer(new MemoryStream(Tones.Create(sound, volume)));
                player.Play();
                _player = player; // ditahan supaya tidak dibersihkan selagi berbunyi
            }
            catch (InvalidOperationException) { } // tidak ada perangkat suara
        });
    }
}
