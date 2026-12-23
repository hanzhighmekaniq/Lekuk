using System.Management;

namespace Lekuk.Windows;

/// <summary>Kecerahan layar bawaan laptop. Monitor luar tidak didukung jalur ini.</summary>
public sealed class BrightnessControl : IDisposable
{
    private const string Scope = @"root\wmi";
    private ManagementEventWatcher? _watcher;
    private volatile int _wanted = -1;
    private int _busy;

    /// <summary>Persen kecerahan baru, dari thread latar belakang.</summary>
    public event Action<int>? Changed;

    /// <returns>Kecerahan sekarang, atau null bila layarnya tidak bisa diatur.</returns>
    public int? Start()
    {
        try
        {
            int? now = Read();
            if (now is null) return null;
            _watcher = new(Scope, "SELECT Brightness FROM WmiMonitorBrightnessEvent");
            _watcher.EventArrived += (_, e) => Changed?.Invoke(Convert.ToInt32(e.NewEvent["Brightness"]));
            _watcher.Start();
            return now;
        }
        catch (Exception ex) when (IsUnavailable(ex)) { return null; }
    }

    public static int? Read()
    {
        try
        {
            using var search = new ManagementObjectSearcher(Scope, "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (var item in search.Get()) using (item) return Convert.ToInt32(item["CurrentBrightness"]);
        }
        catch (Exception ex) when (IsUnavailable(ex)) { }
        return null;
    }

    /// <summary>Boleh dipanggil beruntun selagi penggeser digerakkan; hanya nilai terakhir yang dikirim.</summary>
    public void Set(int percent)
    {
        _wanted = Math.Clamp(percent, 0, 100);
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(() =>
        {
            while (true)
            {
                for (int value = Interlocked.Exchange(ref _wanted, -1); value >= 0; value = Interlocked.Exchange(ref _wanted, -1)) Write(value);
                Interlocked.Exchange(ref _busy, 0);
                if (_wanted < 0 || Interlocked.Exchange(ref _busy, 1) == 1) return;
            }
        });
    }

    private static void Write(int percent)
    {
        try
        {
            using var search = new ManagementObjectSearcher(Scope, "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            foreach (ManagementObject item in search.Get().Cast<ManagementObject>()) using (item) item.InvokeMethod("WmiSetBrightness", [1u, (byte)percent]);
        }
        catch (Exception ex) when (IsUnavailable(ex)) { }
    }

    private static bool IsUnavailable(Exception ex) => ex is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException;

    public void Dispose()
    {
        try { _watcher?.Stop(); } catch (Exception ex) when (IsUnavailable(ex)) { }
        _watcher?.Dispose();
    }
}
