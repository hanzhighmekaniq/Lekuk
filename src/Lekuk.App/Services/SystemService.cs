using System.Windows.Threading;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Keadaan perangkat (suara, layar, jaringan, radio) dan perintah untuk mengubahnya.</summary>
public sealed class SystemService : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly AudioControl _audio = new();
    private readonly BrightnessControl _light = new();
    private readonly Connections _connections = new();
    private readonly DispatcherTimer _networkSettle = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private VolumeKeyHook? _keys;
    private bool _audioReady, _started;
    private long _ownVolumeUntil, _ownLightUntil, _signalAt;
    private RadioStates _beforeAirplane = new(null, null);

    public SystemService()
    {
        _audio.Changed += state => Post(() => OnAudio(state));
        _light.Changed += percent => Post(() => OnBrightness(percent));
        _connections.Changed += () => Post(() => { _networkSettle.Stop(); _networkSettle.Start(); });
        // Jaringan sering putus-sambung sesaat; tunggu tenang sebelum diberitahukan.
        _networkSettle.Tick += (_, _) => { _networkSettle.Stop(); _ = RefreshAsync(); };
    }

    public AudioState Audio { get; private set; } = new();
    public int? Brightness { get; private set; }
    public NetworkState Network { get; private set; } = new(false, "", false, null);

    /// <summary>Kekuatan sinyal tidak dikabarkan Windows, jadi dibaca ulang tiap beberapa detik selama ada yang menampilkannya.</summary>
    public NetworkState FreshNetwork
    {
        get
        {
            if (Network.IsWifi && Environment.TickCount64 > _signalAt + 10_000) { _signalAt = Environment.TickCount64; ReadSignal(); }
            return Network;
        }
    }
    public RadioStates Radios { get; private set; } = new(null, null);
    public bool? Hotspot { get; private set; }
    public bool IsLight { get; private set; } = WindowsTheme.AppsUseLight();
    public bool IsAirplane => Radios is not { Wifi: null, Bluetooth: null } && Radios.Wifi != true && Radios.Bluetooth != true;

    public event Action? Changed;
    /// <summary>Volume atau kecerahan diubah dari luar Lekuk, misalnya lewat keyboard.</summary>
    public event Action? VolumeMoved, BrightnessMoved;
    public event Action<AudioDevice?, AudioDevice?>? OutputChanged;
    public event Action<NetworkState, NetworkState>? NetworkChanged;

    public void Start()
    {
        _audio.Start();
        Task.Run(async () =>
        {
            int? now = _light.Start();
            Post(() => { Brightness = now; Changed?.Invoke(); });
            await _connections.StartAsync();
            var network = Connections.Read();
            Post(() => { Network = network; Radios = _connections.Radios; _started = true; Changed?.Invoke(); });
        });
    }

    /// <summary>Data contoh untuk memeriksa tampilan tanpa menyentuh perangkat.</summary>
    public void Set(AudioState audio, int? brightness, NetworkState network, RadioStates radios, bool? hotspot)
    {
        (Audio, Brightness, Network, Radios, Hotspot) = (audio, brightness, network, radios, hotspot);
        Changed?.Invoke();
    }

    public void SetVolume(float value)
    {
        _ownVolumeUntil = Environment.TickCount64 + 500;
        Audio = Audio with { Volume = value };
        _audio.SetVolume(value);
    }

    public void SetMuted(bool muted)
    {
        _ownVolumeUntil = Environment.TickCount64 + 500;
        _audio.SetMuted(muted);
    }

    public void SetBrightness(int percent)
    {
        _ownLightUntil = Environment.TickCount64 + 1200;
        Brightness = percent;
        _light.Set(percent);
    }

    public void SetLight(bool light)
    {
        IsLight = light;
        Task.Run(() => WindowsTheme.SetLight(light));
        Changed?.Invoke();
    }

    public Task<bool> SetWifiAsync(bool on) => ApplyAsync(() => _connections.SetWifiAsync(on));
    public Task<bool> SetBluetoothAsync(bool on) => ApplyAsync(() => _connections.SetBluetoothAsync(on));
    public Task<bool> SetHotspotAsync(bool on) => ApplyAsync(() => Connections.SetHotspotAsync(on));

    /// <summary>Windows tidak menyediakan sakelar mode pesawat untuk aplikasi, jadi semua radio dimatikan satu per satu.</summary>
    public Task<bool> SetAirplaneAsync(bool on) => ApplyAsync(async () =>
    {
        bool ok = true;
        if (on)
        {
            _beforeAirplane = Radios;
            if (Radios.Wifi == true) ok &= await _connections.SetWifiAsync(false);
            if (Radios.Bluetooth == true) ok &= await _connections.SetBluetoothAsync(false);
            return ok;
        }
        bool nothingKnown = _beforeAirplane is not { Wifi: true } and not { Bluetooth: true };
        if (Radios.Wifi is not null && (nothingKnown || _beforeAirplane.Wifi == true)) ok &= await _connections.SetWifiAsync(true);
        if (Radios.Bluetooth is not null && (nothingKnown || _beforeAirplane.Bluetooth == true)) ok &= await _connections.SetBluetoothAsync(true);
        return ok;
    });

    /// <summary>Mengambil alih tombol volume, atau mengembalikannya ke Windows.</summary>
    public void TakeVolumeKeys(bool take)
    {
        if (take == (_keys is not null)) return;
        _keys?.Dispose();
        _keys = take ? new(key =>
        {
            if (key == VolumeKeyHook.VolumeKey.Mute) _audio.ToggleMute();
            else _audio.Step(key == VolumeKeyHook.VolumeKey.Up);
        }) : null;
    }

    private async void ReadSignal()
    {
        if (!_started) return;
        var now = await Task.Run(Connections.Read);
        // Perubahan jaringannya sendiri tetap lewat jalur biasa, yang menunggu sampai tenang.
        if (now.Name != Network.Name || now.Online != Network.Online || now.Bars == Network.Bars) return;
        Network = now;
        Changed?.Invoke();
    }

    public async Task RefreshAsync()
    {
        if (!_started) return;
        var (network, hotspot) = await Task.Run(() => (Connections.Read(), Connections.ReadHotspot()));
        var last = Network;
        (Network, Hotspot, Radios, IsLight) = (network, hotspot, _connections.Radios, WindowsTheme.AppsUseLight());
        if (last.Online != network.Online || (network.Online && last.Name != network.Name)) NetworkChanged?.Invoke(last, network);
        Changed?.Invoke();
    }

    private async Task<bool> ApplyAsync(Func<Task<bool>> change)
    {
        bool ok = await Task.Run(change);
        await RefreshAsync();
        return ok;
    }

    private void OnAudio(AudioState next)
    {
        var last = Audio;
        Audio = next;
        bool first = !_audioReady;
        _audioReady = true;
        Changed?.Invoke();
        if (first) return;
        if (last.Device?.Id != next.Device?.Id) OutputChanged?.Invoke(last.Device, next.Device);
        else if ((next.FromKey || last.Volume != next.Volume || last.Muted != next.Muted) && Environment.TickCount64 > _ownVolumeUntil) VolumeMoved?.Invoke();
    }

    private void OnBrightness(int percent)
    {
        bool own = Environment.TickCount64 <= _ownLightUntil;
        if (own || Brightness == percent) return;
        Brightness = percent;
        Changed?.Invoke();
        BrightnessMoved?.Invoke();
    }

    private void Post(Action action) => _dispatcher.BeginInvoke(action);

    public void Dispose()
    {
        _networkSettle.Stop();
        _keys?.Dispose();
        _audio.Dispose();
        _light.Dispose();
        _connections.Dispose();
    }
}
