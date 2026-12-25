using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

/// <summary>Notifikasi Windows yang diteruskan ke notch, bila pengguna mengizinkan.</summary>
public sealed class NotificationService(SettingsService settings, AlertService alerts)
{
    private static readonly TimeSpan Fallback = TimeSpan.FromSeconds(30);

    private readonly HashSet<uint> _seen = [];
    private IReadOnlyList<WindowsNotification> _items = [];
    private (uint, uint)? _stamp;
    private DateTime _checked;
    private bool _busy, _primed, _sample;

    public event Action? Changed;

    public bool IsOn => settings.Current.WindowsNotifications;
    public bool IsAllowed { get; private set; }

    /// <summary>Notifikasi hari ini yang masih ada di Windows, terbaru lebih dulu.</summary>
    public IEnumerable<WindowsNotification> Today => IsOn ? _items.Where(n => n.At.LocalDateTime.Date == DateTime.Today) : [];

    /// <returns>Salah bila Windows tidak memberi izin.</returns>
    public async Task<bool> EnableAsync()
    {
        IsAllowed = await Notifications.RequestAsync();
        if (!IsAllowed) { Changed?.Invoke(); return false; }
        settings.Update(s => s.WindowsNotifications = true);
        await ReadAsync();
        return true;
    }

    public void Tick(DateTime now)
    {
        if (!IsOn || _busy || _sample) return;
        var stamp = Notifications.ChangeStamp();
        // Membaca daftarnya mahal, jadi hanya saat penandanya berubah; tanpa penanda, cukup sesekali.
        if (_primed && (stamp is null ? now - _checked < Fallback : stamp == _stamp)) return;
        (_stamp, _checked) = (stamp, now);
        _ = ReadAsync();
    }

    public void Dismiss(WindowsNotification item)
    {
        _items = [.. _items.Where(n => n.Id != item.Id)];
        Task.Run(() => Notifications.Remove(item.Id));
        Changed?.Invoke();
    }

    public void Open(WindowsNotification item)
    {
        if (item.AppId.Length > 0) Shell.Open(InstalledApps.Folder + item.AppId);
    }

    /// <summary>Data contoh; notifikasi pengguna yang sebenarnya tidak dibaca lagi.</summary>
    public void Set(IReadOnlyList<WindowsNotification> items) { (_items, IsAllowed, _sample) = (items, true, true); Changed?.Invoke(); }

    private async Task ReadAsync()
    {
        _busy = true;
        var found = await Task.Run(Notifications.ReadAsync);
        IsAllowed = found is not null || Notifications.IsAllowed;
        _busy = false;
        if (found is null) { Changed?.Invoke(); return; }
        var fresh = found.Where(n => _seen.Add(n.Id)).ToList();
        _items = found;
        // Yang sudah ada sebelum Lekuk berjalan tidak dimunculkan lagi.
        if (_primed && settings.Current.NotificationPopups)
            foreach (var n in fresh.Where(n => n.App is not ("HanzDeck" or "Lekuk") && !settings.Current.MutedApps.Contains(n.App) && DateTimeOffset.Now - n.At < TimeSpan.FromMinutes(1)).Take(3).Reverse()) Popup(n);
        _primed = true;
        Changed?.Invoke();
    }

    private void Popup(WindowsNotification n)
    {
        bool preview = settings.Current.NotificationPreview;
        alerts.Show(new(preview ? n.Title : n.App, preview ? n.Body : T("Notifikasi baru"), "\uE91C")
        {
            Sound = AlertSound.None, // Windows sudah membunyikan suaranya sendiri
            IconTarget = n.AppId.Length > 0 ? InstalledApps.Folder + n.AppId : null,
            Logged = false,
            Clicked = () => Open(n),
        });
    }
}
