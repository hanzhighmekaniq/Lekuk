using System.Runtime.InteropServices;
using System.Text;
using Lekuk.Core.Control;

namespace Lekuk.Windows;

/// <param name="Signal">0 sampai 100.</param>
/// <param name="Profile">Nama profil yang tersimpan di Windows; kosong bila belum pernah dipakai.</param>
public sealed record WifiNetwork(string Name, int Signal, WifiLock Lock, bool IsConnected, string Profile)
{
    public bool IsKnown => Profile.Length > 0;
    internal byte[] Ssid { get; init; } = [];
    internal bool Old { get; init; }
}

public enum WifiAccess { Ready, NoPermission, NoDevice }

/// <summary>Jaringan Wi-Fi di sekitar. Semua panggilannya bisa lama, jadi jangan dari thread tampilan.</summary>
public static class WifiNetworks
{
    private const int Refused = 5, NetworkSize = 628, InterfaceSize = 532, NameSize = 512;

    public static (WifiAccess Access, WifiNetwork[] Networks) Read()
    {
        return Use((handle, device) =>
        {
            int error = WlanGetAvailableNetworkList(handle, in device, 0, 0, out nint list);
            // Sejak Windows 11 24H2, daftar Wi-Fi hanya diberikan bila izin lokasi menyala.
            if (error != 0) return (error == Refused ? WifiAccess.NoPermission : WifiAccess.Ready, Array.Empty<WifiNetwork>());
            try
            {
                var all = Enumerable.Range(0, Marshal.ReadInt32(list)).Select(i => Parse(list + 8 + i * NetworkSize)).Where(n => n.Name.Trim().Length > 0);
                // Satu nama bisa muncul dua kali: sekali sebagai profil tersimpan, sekali sebagai jaringan biasa.
                return (WifiAccess.Ready, all.GroupBy(n => n.Name).Select(g => g.OrderByDescending(n => n.IsConnected).ThenByDescending(n => n.IsKnown).First() with { Signal = g.Max(n => n.Signal) }).ToArray());
            }
            finally { WlanFreeMemory(list); }
        }, (WifiAccess.NoDevice, []));
    }

    /// <summary>Meminta pencarian baru; hasilnya menyusul beberapa detik kemudian lewat <see cref="Read"/>.</summary>
    public static void Scan() => Use((handle, device) => WlanScan(handle, in device, 0, 0, 0), 0);

    public static bool Disconnect() => Use((handle, device) => WlanDisconnect(handle, in device, 0) == 0, false);

    /// <param name="password">Diperlukan untuk jaringan terkunci yang belum tersimpan, atau untuk mengganti kata sandi lamanya.</param>
    /// <returns>Benar setelah benar-benar tersambung.</returns>
    public static bool Connect(WifiNetwork network, string password = "") => Use((handle, device) =>
    {
        string profile = network.Profile.Length > 0 ? network.Profile : network.Name;
        bool fresh = !network.IsKnown;
        if (fresh || password.Length > 0)
        {
            string xml = WifiProfile.Create(profile, network.Ssid, network.Lock, password, network.Old);
            int error = WlanSetProfile(handle, in device, 0, xml, null, true, 0, out _);
            if (error == Refused) error = WlanSetProfile(handle, in device, 2, xml, null, true, 0, out _); // hanya untuk pengguna ini
            if (error != 0) return false;
        }
        var how = new Parameters { Profile = profile, Type = 1 };
        bool ok = WlanConnect(handle, in device, in how, 0) == 0 && Wait(handle, device, profile);
        // Kata sandi yang salah tidak disimpan, supaya Windows tidak terus mencobanya.
        if (!ok && fresh) WlanDeleteProfile(handle, in device, profile, 0);
        return ok;
    }, false);

    private static bool Wait(nint handle, Guid device, string profile)
    {
        long start = Environment.TickCount64, idle = 0;
        while (Environment.TickCount64 - start < 20_000)
        {
            Thread.Sleep(250);
            var (state, name) = Current(handle, device);
            long now = Environment.TickCount64;
            if (state == 1 && name == profile) return true;
            if (state == 1 && now - start > 2500) return false; // kembali ke jaringan sebelumnya
            if (state is 4 or 1) { if (idle == 0) idle = now; else if (now - idle > 4000) return false; } else idle = 0;
        }
        return false;
    }

    /// <returns>1 berarti tersambung, 4 terputus.</returns>
    private static (int State, string Profile) Current(nint handle, Guid device)
    {
        if (WlanQueryInterface(handle, in device, 7, 0, out _, out nint data, 0) != 0) return (4, "");
        try { return (Marshal.ReadInt32(data), Marshal.PtrToStringUni(data + 8) ?? ""); }
        finally { WlanFreeMemory(data); }
    }

    private static WifiNetwork Parse(nint at)
    {
        int length = Math.Clamp(Marshal.ReadInt32(at, NameSize), 0, 32), auth = Marshal.ReadInt32(at, 612), cipher = Marshal.ReadInt32(at, 616), flags = Marshal.ReadInt32(at, 620);
        var ssid = new byte[length];
        Marshal.Copy(at + NameSize + 4, ssid, 0, length);
        bool secure = Marshal.ReadInt32(at, 608) != 0;
        var kind = auth switch { _ when !secure => WifiLock.Open, 4 => WifiLock.Wpa, 7 => WifiLock.Wpa2, 9 => WifiLock.Wpa3, 10 => WifiLock.Enhanced, _ => WifiLock.Other };
        return new(Encoding.UTF8.GetString(ssid), Marshal.ReadInt32(at, 604), kind, (flags & 1) != 0, (flags & 2) != 0 ? Marshal.PtrToStringUni(at) ?? "" : "") { Ssid = ssid, Old = cipher == 2 };
    }

    private static TResult Use<TResult>(Func<nint, Guid, TResult> work, TResult none)
    {
        if (WlanOpenHandle(2, 0, out _, out nint handle) != 0) return none;
        try
        {
            if (WlanEnumInterfaces(handle, 0, out nint list) != 0) return none;
            Guid[] devices;
            try { devices = [.. Enumerable.Range(0, Marshal.ReadInt32(list)).Select(i => Marshal.PtrToStructure<Guid>(list + 8 + i * InterfaceSize))]; }
            finally { WlanFreeMemory(list); }
            return devices.Length == 0 ? none : work(handle, devices[0]);
        }
        finally { WlanCloseHandle(handle, 0); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Parameters { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public nint Ssid, Stations; public int Type, Flags; }

    [DllImport("wlanapi.dll")] private static extern int WlanOpenHandle(int version, nint reserved, out int negotiated, out nint handle);
    [DllImport("wlanapi.dll")] private static extern int WlanCloseHandle(nint handle, nint reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanEnumInterfaces(nint handle, nint reserved, out nint list);
    [DllImport("wlanapi.dll")] private static extern int WlanGetAvailableNetworkList(nint handle, in Guid device, int flags, nint reserved, out nint list);
    [DllImport("wlanapi.dll")] private static extern int WlanScan(nint handle, in Guid device, nint ssid, nint data, nint reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanConnect(nint handle, in Guid device, in Parameters parameters, nint reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanDisconnect(nint handle, in Guid device, nint reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanQueryInterface(nint handle, in Guid device, int what, nint reserved, out int size, out nint data, nint type);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern int WlanSetProfile(nint handle, in Guid device, int flags, string xml, string? security, bool overwrite, nint reserved, out int reason);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern int WlanDeleteProfile(nint handle, in Guid device, string name, nint reserved);
    [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(nint memory);
}
