using global::Windows.Foundation.Metadata;
using global::Windows.UI.Notifications;
using global::Windows.UI.Notifications.Management;

namespace Lekuk.Windows;

/// <param name="AppId">Bisa dipakai untuk membuka aplikasinya lewat shell:AppsFolder.</param>
public sealed record WindowsNotification(uint Id, string App, string AppId, string Title, string Body, DateTimeOffset At);

/// <summary>
/// Membaca notifikasi Windows. Event perubahannya tidak tersedia untuk aplikasi tanpa paket, dan sekali membaca butuh
/// sekitar 0,1 detik kerja prosesor, jadi <see cref="ChangeStamp"/> dipakai untuk tahu kapan perlu membaca.
/// </summary>
public static class Notifications
{
    private static readonly string Marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db-shm");

    /// <summary>Berubah setiap kali daftar notifikasi Windows berubah. Null bila penandanya tidak bisa dibaca.</summary>
    /// <remarks>Penghitung transaksi pada indeks WAL SQLite; hanya 24 byte pertama yang dibaca, isi notifikasinya tidak.</remarks>
    public static (uint Changes, uint Frames)? ChangeStamp()
    {
        try
        {
            Span<byte> head = stackalloc byte[24];
            using var file = new FileStream(Marker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            return file.ReadAtLeast(head, 24, false) == 24 ? (BitConverter.ToUInt32(head[8..]), BitConverter.ToUInt32(head[16..])) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public static bool IsAllowed
    {
        get
        {
            try { return ApiInformation.IsTypePresent("Windows.UI.Notifications.Management.UserNotificationListener") && UserNotificationListener.Current.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed; }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    /// <summary>Panggil dari thread tampilan; Windows bisa menanyakan izin kepada pengguna.</summary>
    public static async Task<bool> RequestAsync()
    {
        try { return await UserNotificationListener.Current.RequestAccessAsync() == UserNotificationListenerAccessStatus.Allowed; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <returns>Null bila gagal dibaca.</returns>
    public static async Task<IReadOnlyList<WindowsNotification>?> ReadAsync()
    {
        try
        {
            var found = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            var result = new List<WindowsNotification>();
            foreach (var n in found)
            {
                var text = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text.Trim()).Where(t => t.Length > 0).ToList() ?? [];
                string app = "", id = "";
                try { (app, id) = (n.AppInfo.DisplayInfo.DisplayName, n.AppInfo.AppUserModelId); }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or NullReferenceException) { } // aplikasinya sudah dihapus
                if (text.Count > 0) result.Add(new(n.Id, app, id, text[0], string.Join("\n", text.Skip(1)), n.CreationTime));
            }
            return [.. result.OrderByDescending(n => n.At)];
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return null; }
    }

    public static void Remove(uint id)
    {
        try { UserNotificationListener.Current.RemoveNotification(id); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException) { }
    }
}
