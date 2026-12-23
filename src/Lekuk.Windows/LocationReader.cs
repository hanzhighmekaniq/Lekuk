using global::Windows.Devices.Geolocation;

namespace Lekuk.Windows;

public static class LocationReader
{
    /// <summary>Lokasi perangkat bila Windows mengizinkan. Panggil dari thread tampilan.</summary>
    public static async Task<(double Latitude, double Longitude, double Elevation)?> ReadAsync()
    {
        try
        {
            if (await Geolocator.RequestAccessAsync() != GeolocationAccessStatus.Allowed) return null;
            var locator = new Geolocator { DesiredAccuracyInMeters = 3000 };
            var found = await locator.GetGeopositionAsync(TimeSpan.FromHours(6), TimeSpan.FromSeconds(12));
            var p = found.Coordinate.Point.Position;
            return (p.Latitude, p.Longitude, Math.Max(0, p.Altitude));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException or TaskCanceledException) { return null; }
    }
}
