using System.IO;
using System.Media;
using System.Windows.Media;
using System.Windows.Threading;
using Lekuk.Core;

namespace Lekuk.App;

public sealed record AlertAction(string Label, Action Run);

public sealed record Alert(string Title, string Body = "", string Icon = "\uEA8F")
{
    private static int _count;
    /// <summary>Tetap sama di salinannya, untuk mencari catatannya.</summary>
    public int Key { get; private init; } = Interlocked.Increment(ref _count);
    public IReadOnlyList<AlertAction> Actions { get; init; } = [];
    /// <summary>Null berarti nada pilihan pengguna.</summary>
    public AlertSound? Sound { get; init; }
    /// <summary>Penting: tampil empat kali lebih lama, dan ditandai terlewat bila tidak sempat dilihat.</summary>
    public bool Persistent { get; init; }
    public string? ImagePath { get; init; }
    public ImageSource? Picture { get; init; }
    /// <summary>Aplikasi asal, untuk menampilkan ikonnya.</summary>
    public string? IconTarget { get; init; }
    /// <summary>Ditampilkan dengan warna peringatan.</summary>
    public bool Warn { get; init; }
    /// <summary>Dicatat di aktivitas hari ini.</summary>
    public bool Logged { get; init; } = true;
    /// <summary>Dijalankan saat kartunya diklik.</summary>
    public Action? Clicked { get; init; }
    /// <summary>Nadanya diulang selama pesan belum ditanggapi.</summary>
    public bool RepeatSound { get; init; }
    /// <summary>Tampil di halaman notch ini, bukan sebagai kartu.</summary>
    public NotchPage? Page { get; init; }
    /// <summary>Juga dikirim sebagai notifikasi Windows, yang tetap ada di pusat notifikasinya.</summary>
    public bool Desktop { get; init; }
    /// <summary>Notch ikut berdenyut saat pesannya muncul.</summary>
    public bool Pulse { get; init; }
}

/// <param name="Missed">Penting, tetapi hilang sebelum sempat dilihat.</param>
public sealed record AlertEntry(DateTime At, Alert Alert, bool Missed = false);

/// <summary>Satu pintu untuk semua peringatan, supaya mode tenang dan suara berlaku seragam.</summary>
public sealed class AlertService(SettingsService settings)
{
    private readonly List<AlertEntry> _today = [];
    private readonly DispatcherTimer _repeat = new() { Interval = TimeSpan.FromSeconds(6) };
    private SoundPlayer? _player;
    private int _repeats;

    public event Action<Alert>? Raised;
    public event Action? TodayChanged;

    /// <summary>Peringatan hari ini, terbaru lebih dulu. Yang terlewat tetap ada sampai dilihat, juga setelah harinya berganti.</summary>
    public IReadOnlyList<AlertEntry> Today
    {
        get
        {
            _today.RemoveAll(x => x.At.Date != DateTime.Today && !x.Missed);
            return _today;
        }
    }

    public int Missed => _today.Count(x => x.Missed);

    /// <summary>Peringatan ini hilang sebelum sempat dilihat.</summary>
    public void Miss(Alert alert)
    {
        int index = alert.Persistent ? _today.FindIndex(x => x.Alert.Key == alert.Key) : -1;
        if (index < 0 || _today[index].Missed) return;
        _today[index] = _today[index] with { Missed = true };
        TodayChanged?.Invoke();
    }

    /// <summary>Daftarnya sudah dilihat pengguna.</summary>
    public void SeeAll()
    {
        if (Missed == 0) return;
        for (int i = 0; i < _today.Count; i++) _today[i] = _today[i] with { Missed = false };
        TodayChanged?.Invoke();
    }

    public void ClearToday()
    {
        _today.Clear();
        TodayChanged?.Invoke();
    }

    /// <summary>Saat naskah prompter berjalan, peringatan hanya dicatat.</summary>
    public Func<bool> IsHeldBack { get; set; } = () => false;

    public bool IsQuiet => settings.Current.QuietMode || IsHeldBack();

    public void Show(Alert alert)
    {
        if (alert.Logged)
        {
            _today.Insert(0, new(DateTime.Now, alert with { Picture = null }, alert.Persistent && IsQuiet));
            if (_today.Count > 100) _today.RemoveAt(100);
            TodayChanged?.Invoke();
        }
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
