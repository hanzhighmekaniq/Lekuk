using Lekuk.Core.Daily;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Menjaga kota tetap sesuai lokasi perangkat, bila pengguna memintanya.</summary>
public sealed class PlaceFollower(SettingsService settings)
{
    /// <summary>Pindah kurang dari ini tidak mengubah jadwal salat maupun cuaca secara berarti.</summary>
    private const double Near = 8;

    private DateTime _next;

    public void Tick(DateTime now)
    {
        if (settings.Current.PlaceAuto && now >= _next) _ = ReadAsync();
    }

    /// <returns>Salah bila lokasinya tidak bisa dibaca, misalnya karena tidak diizinkan.</returns>
    public async Task<bool> ReadAsync()
    {
        _next = DateTime.Now.AddHours(1);
        if (await LocationReader.ReadAsync() is not { } here) return false;
        if (settings.Current.Place is { } old && old.KilometersTo(here.Latitude, here.Longitude) < Near) return true;
        settings.Update(s => s.Place = At(here));
        return true;
    }

    public static Place At((double Latitude, double Longitude, double Elevation) here) =>
        new(T("Lokasi saya"), Math.Round(here.Latitude, 3), Math.Round(here.Longitude, 3), "", Math.Round(here.Elevation));
}
