namespace Lekuk.Core;

public static class FrameRatePolicy
{
    public const int FallbackHz = 60;
    public const int BatterySaverCap = 60;

    /// <param name="requested">FPS pilihan pengguna, atau null untuk otomatis.</param>
    /// <param name="displayHz">Refresh rate monitor; 0 atau 1 berarti tidak diketahui.</param>
    public static int Resolve(int? requested, int displayHz, bool batterySaver)
    {
        int hz = displayHz > 1 ? displayHz : FallbackHz;
        if (requested is int fixedRate)
            return Math.Clamp(fixedRate, 1, hz);
        return batterySaver ? Math.Min(hz, BatterySaverCap) : hz;
    }
}

/// <summary>Menjaga jadwal frame tetap di garis waktu monitor, termasuk saat FPS bukan pembagi Hz.</summary>
public sealed class FramePacer
{
    private double _next;
    private TimeSpan _last;
    private int _fps;

    public void Reset() => _fps = 0;

    public bool TryAdvance(TimeSpan now, int fps, out double seconds)
    {
        fps = Math.Max(1, fps);
        double time = now.TotalSeconds, interval = 1.0 / fps;
        if (_fps != fps || now < _last)
        {
            _fps = fps;
            _last = now;
            _next = time + interval;
            seconds = Math.Min(interval, 0.05);
            return true;
        }

        seconds = 0;
        // Waktu presentasi WPF bisa dibulatkan ke milidetik. Sisa waktu dibawa ke frame berikutnya.
        if (now == _last || time + 0.001 < _next) return false;
        seconds = Math.Min((now - _last).TotalSeconds, 0.05);
        _last = now;
        _next += interval;
        if (_next <= time + 0.001) _next = time + interval;
        return true;
    }
}
