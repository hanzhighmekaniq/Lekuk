namespace Lekuk.Core.Control;

public enum ControlModule { Wifi, Bluetooth, Hotspot, Airplane, Mute, Quiet, DarkMode, Lock, Capture, Power, Display, Sound, Music, Cast, Project }

public enum ControlSize { Small, Medium, Large }

/// <summary>Pesan singkat di bilah tertutup, seperti volume atau pengisi daya.</summary>
/// <param name="Level">0 sampai 1 untuk menampilkan bilah; null untuk teks.</param>
/// <param name="Warn">Ditampilkan dengan warna peringatan.</param>
public sealed record HudMessage(string Icon, string Text, double? Level = null, string Value = "", bool Warn = false);

/// <summary>Kapan baterai lemah perlu diberitahukan: sekali di 20% dan sekali di 10%, lalu diam sampai diisi lagi.</summary>
public sealed class BatteryWatch
{
    private int _warned = 100;

    /// <returns>Benar tepat saat ambang baru dilewati.</returns>
    public bool ShouldWarn(int? percent, bool pluggedIn)
    {
        if (percent is not int p) return false;
        if (pluggedIn || p > 25) { _warned = 100; return false; }
        int limit = p <= 10 ? 10 : p <= 20 ? 20 : 100;
        if (limit >= _warned) return false;
        _warned = limit;
        return true;
    }
}
