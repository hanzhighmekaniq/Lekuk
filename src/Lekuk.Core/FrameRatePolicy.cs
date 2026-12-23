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
