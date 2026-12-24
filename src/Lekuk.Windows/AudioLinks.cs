using System.Runtime.InteropServices;
using static Lekuk.Windows.AudioControl;

namespace Lekuk.Windows;

/// <summary>Memilih perangkat suara bawaan dan menyambungkan headset Bluetooth. Jangan dipanggil dari thread tampilan.</summary>
public static class AudioLinks
{
    private const uint Active = 1, Unplugged = 8;

    /// <summary>Perangkat keluaran yang sedang bisa dipakai.</summary>
    public static (AudioDevice[] Devices, string Current) Outputs()
    {
        try
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            string current = "";
            if (devices.GetDefaultAudioEndpoint(0, 1, out var now) == 0) now?.GetId(out current);
            return ([.. Endpoints(devices, 0, Active).Select(AudioControl.Describe)], current);
        }
        catch (COMException) { return ([], ""); }
    }

    /// <summary>Menjadikan perangkat ini keluaran bawaan untuk semua keperluan.</summary>
    public static bool Use(string id)
    {
        try
        {
            var policy = (IPolicyConfig)new PolicyConfig();
            return Enumerable.Range(0, 3).All(role => policy.SetDefaultEndpoint(id, role) == 0);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return false; }
    }

    /// <param name="address">Alamat Bluetooth tanpa titik dua.</param>
    public static bool Connect(string address, bool on)
    {
        try
        {
            bool any = false;
            foreach (var control in Links(address))
            {
                var ask = new KSPROPERTY(new("7fa06c40-b8f6-4c7e-8556-e8c33a12e54d"), on ? 0u : 1u);
                any |= control.KsProperty(in ask, (uint)Marshal.SizeOf<KSPROPERTY>(), 0, 0, out _) == 0;
            }
            return any;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return false; }
    }

    /// <summary>Banyaknya jalur suara perangkat ini yang bisa disambungkan.</summary>
    public static int Count(string address)
    {
        try { return Links(address).Count; }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return 0; }
    }

    // Headset yang terputus tetap tercatat sebagai perangkat suara yang dicabut; di belakangnya ada penggerak Bluetooth yang bisa diminta menyambung.
    private static List<IKsControl> Links(string address)
    {
        var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        var found = new List<IKsControl>();
        foreach (var endpoint in Endpoints(devices, 2, Active | Unplugged))
        {
            var id = typeof(IDeviceTopology).GUID;
            if (endpoint.Activate(in id, 23, 0, out object? topology) != 0 || topology is not IDeviceTopology shape || shape.GetConnector(0, out var plug) != 0 || plug is null) continue;
            if (plug.GetDeviceIdConnectedTo(out string? behind) != 0 || behind is null || !behind.Contains(address, StringComparison.OrdinalIgnoreCase)) continue;
            id = typeof(IKsControl).GUID;
            if (devices.GetDevice(behind, out var filter) == 0 && filter?.Activate(in id, 23, 0, out object? control) == 0 && control is IKsControl link) found.Add(link);
        }
        return found;
    }

    private static List<IMMDevice> Endpoints(IMMDeviceEnumerator devices, int flow, uint states)
    {
        var found = new List<IMMDevice>();
        if (devices.EnumAudioEndpoints(flow, states, out nint raw) != 0 || raw == 0) return found;
        var all = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(raw);
        Marshal.Release(raw);
        all.GetCount(out uint count);
        for (uint i = 0; i < count; i++) if (all.Item(i, out var device) == 0 && device is not null) found.Add(device);
        return found;
    }

    [StructLayout(LayoutKind.Sequential)] internal readonly struct KSPROPERTY(Guid set, uint id) { public readonly Guid Set = set; public readonly uint Id = id, Flags = 1; }

    [ComImport, Guid("0bd7a1be-7a1a-44db-8397-cc5392387b5e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice? device);
    }

    [ComImport, Guid("2a07407e-6497-4a18-9787-32f79bd0d98f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out uint count);
        [PreserveSig] int GetConnector(uint index, out IConnector? connector);
    }

    [ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        [PreserveSig] int GetType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(nint other);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected([MarshalAs(UnmanagedType.Bool)] out bool on);
        [PreserveSig] int GetConnectedTo(out nint other);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string? id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string? id);
    }

    [ComImport, Guid("28f54685-06fd-11d2-b27a-00a0c9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl { [PreserveSig] int KsProperty(in KSPROPERTY property, uint size, nint data, uint length, out uint returned); }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] private class PolicyConfig;

    // Tidak didokumentasikan Microsoft, tetapi tidak berubah sejak Windows 7. Sepuluh fungsi pertamanya tidak dipakai.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
