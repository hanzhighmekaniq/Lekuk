using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Mengaktifkan pembaca putaran kipas, dari Pengaturan atau dari ajakan yang muncul sekali.</summary>
public static class FanSetup
{
    /// <returns>Hasilnya dalam kalimat untuk pengguna.</returns>
    public static async Task<string> SetAsync(bool on) => T(await SensorService.SetAsync(on) switch
    {
        SensorSetup.Done when on => "Putaran kipas sudah terbaca. Tambahkan Kipas di Bar atas untuk melihatnya di sana.",
        SensorSetup.Done => "Pembaca putaran kipas sudah dihapus.",
        SensorSetup.Refused => "Izin administrator tidak diberikan.",
        SensorSetup.NoFans => "Laptop ini tidak menyediakan putaran kipasnya.",
        _ => "Pembaca putaran kipas tidak bisa diubah. Coba lagi.",
    });

    public static bool ShouldInvite(AppServices app) => !app.Settings.Current.FanInvited && SensorService.IsOffered && !SensorService.IsInstalled;

    /// <summary>Tanpa ajakan ini, pilihannya hanya ditemukan oleh yang membuka Pengaturan.</summary>
    public static void Invite(AppServices app)
    {
        app.Settings.Update(s => s.FanInvited = true);
        app.Alerts.Show(new(T("Tampilkan putaran kipas laptop?"), T("Windows meminta izin administrator sekali. Bisa juga nanti di Pengaturan, bagian Umum."), "\uE9F5")
        {
            Persistent = true,
            Actions = [new(T("Aktifkan"), () => _ = TurnOnAsync(app)), new(T("Nanti"), () => { })],
        });
    }

    private static async Task TurnOnAsync(AppServices app) => app.Alerts.Show(new(T("Putaran kipas"), await SetAsync(true), "\uE9F5"));
}
