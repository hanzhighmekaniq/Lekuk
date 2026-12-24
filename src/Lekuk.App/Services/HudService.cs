using Lekuk.Core.Control;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Menentukan perubahan perangkat mana yang perlu ditampilkan sebentar di notch.</summary>
public sealed class HudService
{
    private readonly SettingsService _settings;
    private readonly SystemService _system;
    private readonly AlertService _alerts;
    private readonly MediaService _media;
    private readonly BatteryWatch _battery = new();
    private bool? _pluggedIn;

    public HudService(SettingsService settings, SystemService system, AlertService alerts, MediaService media)
    {
        (_settings, _system, _alerts, _media) = (settings, system, alerts, media);
        system.VolumeMoved += () => { if (settings.Current.HudVolume) Raised?.Invoke(Volume(system.Audio)); };
        system.BrightnessMoved += () => { if (settings.Current.HudBrightness && system.Brightness is int p) Raised?.Invoke(Brightness(p)); };
        system.OutputChanged += OnOutput;
        system.NetworkChanged += OnNetwork;
    }

    public event Action<HudMessage>? Raised;

    public void Show(HudMessage message) => Raised?.Invoke(message);

    public static HudMessage Volume(AudioState audio)
    {
        double level = audio.Volume ?? 0;
        return audio.Muted ? new("\uE74F", "", 0, T("Disenyapkan")) : new(VolumeIcon(level), "", level, $"{Math.Round(level * 100)}%");
    }

    public static string VolumeIcon(double level) => level switch { <= 0 => "\uE992", < 0.34 => "\uE993", < 0.67 => "\uE994", _ => "\uE995" };

    public static HudMessage Brightness(int percent) => new("\uE706", "", percent / 100.0, $"{percent}%");

    public void CapsLock(bool on)
    {
        if (_settings.Current.HudCapsLock) Raised?.Invoke(new("\uE84B", on ? T("Caps Lock aktif") : T("Caps Lock mati")));
    }

    public void Tick(PowerState power)
    {
        bool changed = _pluggedIn is bool before && before != power.PluggedIn;
        _pluggedIn = power.PluggedIn;
        if (power.Percent is not int percent || !_settings.Current.HudPower) return;
        if (changed && !_alerts.IsQuiet)
            Raised?.Invoke(power.PluggedIn ? new("\uE945", T("Mengisi daya"), Value: $"{percent}%") : new("\uE83F", T("Memakai baterai"), Value: $"{percent}%"));
        if (_battery.ShouldWarn(percent, power.PluggedIn))
            _alerts.Show(new(T("Baterai tinggal {0}%", percent), T("Hubungkan pengisi daya."), "\uE850") { Warn = true });
    }

    private void OnOutput(AudioDevice? before, AudioDevice? after)
    {
        if (before?.IsHeadset == after?.IsHeadset || before is null) return;
        bool plugged = after?.IsHeadset == true, paused = false;
        if (!plugged && _settings.Current.HeadsetPausesMusic && _media.Current is { IsPlaying: true })
        {
            _ = _media.Pause();
            paused = true;
        }
        if (!_settings.Current.HudHeadset) return;
        Raised?.Invoke(plugged ? new("\uE7F6", T("Headset terhubung")) : new("\uE7F6", paused ? T("Headset dilepas, musik dijeda") : T("Headset dilepas")));
    }

    private void OnNetwork(NetworkState before, NetworkState after)
    {
        if (!_settings.Current.HudNetwork || _alerts.IsQuiet) return;
        Raised?.Invoke(after.Online ? new(after.IsWifi ? "\uE701" : "\uE839", T("Tersambung ke {0}", after.Name)) : new("\uF384", T("Internet terputus"), Warn: true));
    }
}
