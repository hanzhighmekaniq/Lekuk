using System.IO;
using System.Media;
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
}

/// <summary>Satu pintu untuk semua peringatan, supaya mode tenang dan suara berlaku seragam.</summary>
public sealed class AlertService(SettingsService settings)
{
    private readonly List<(DateTime At, Alert Alert)> _today = [];
    private SoundPlayer? _player;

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
        Raised?.Invoke(alert);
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
