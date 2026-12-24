using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public sealed record AudioDevice(string Id, string Name, bool IsHeadset);

/// <param name="Volume">0 sampai 1; null bila tidak ada perangkat suara.</param>
/// <param name="FromKey">Akibat tombol volume, jadi perlu ditampilkan walau nilainya sudah mentok.</param>
public sealed record AudioState(float? Volume = null, bool Muted = false, AudioDevice? Device = null, bool FromKey = false);

/// <summary>
/// Volume perangkat keluaran bawaan. Semua panggilan COM dilakukan berurutan di thread latar belakang,
/// karena objek suara tidak boleh dipakai bergantian dengan thread tampilan.
/// </summary>
public sealed class AudioControl : IDisposable
{
    private readonly object _queueLock = new();
    private readonly DeviceEvents _deviceEvents;
    private readonly VolumeEvents _volumeEvents;
    private Task _work = Task.CompletedTask;
    private IMMDeviceEnumerator? _devices;
    private IAudioEndpointVolume? _volume;
    private AudioDevice? _device;

    public AudioControl()
    {
        _volumeEvents = new((level, muted) => Changed?.Invoke(new(level, muted, _device)));
        // Callback perangkat tidak boleh memanggil API perangkat langsung.
        _deviceEvents = new(() => Queue(() => { Connect(); Publish(); }));
    }

    /// <summary>Datang dari thread latar belakang.</summary>
    public event Action<AudioState>? Changed;

    public void Start() => Queue(() =>
    {
        _devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        _devices.RegisterEndpointNotificationCallback(_deviceEvents);
        Connect();
        Publish();
    });

    public void SetVolume(float value) => Queue(() => { var none = Guid.Empty; _volume?.SetMasterVolumeLevelScalar(Math.Clamp(value, 0, 1), in none); });
    public void SetMuted(bool value) => Queue(() => { var none = Guid.Empty; _volume?.SetMute(value, in none); });

    /// <summary>Satu langkah seperti tombol volume di keyboard.</summary>
    public void Step(bool up) => Queue(() =>
    {
        var none = Guid.Empty;
        if (up) { _volume?.VolumeStepUp(in none); _volume?.SetMute(false, in none); }
        else _volume?.VolumeStepDown(in none);
        Publish(fromKey: true);
    });

    public void ToggleMute() => Queue(() =>
    {
        var none = Guid.Empty;
        if (_volume is null) return;
        _volume.GetMute(out bool muted);
        _volume.SetMute(!muted, in none);
        Publish(fromKey: true);
    });

    private void Publish(bool fromKey = false)
    {
        float level = 0;
        bool muted = false;
        bool ok = _volume is not null && _volume.GetMasterVolumeLevelScalar(out level) == 0 && _volume.GetMute(out muted) == 0;
        Changed?.Invoke(new(ok ? level : null, muted, _device, fromKey));
    }

    private void Connect()
    {
        Disconnect();
        _device = null;
        if (_devices is null || _devices.GetDefaultAudioEndpoint(0, 1, out var device) != 0 || device is null) return;
        var id = typeof(IAudioEndpointVolume).GUID;
        if (device.Activate(in id, 23, 0, out object? volume) != 0) return;
        _volume = (IAudioEndpointVolume?)volume;
        _volume?.RegisterControlChangeNotify(_volumeEvents);
        _device = Describe(device);
    }

    private void Disconnect()
    {
        _volume?.UnregisterControlChangeNotify(_volumeEvents);
        _volume = null;
    }

    internal static AudioDevice Describe(IMMDevice device)
    {
        device.GetId(out string id);
        string name = "";
        uint form = 0;
        if (device.OpenPropertyStore(0, out var store) == 0 && store is not null)
        {
            var key = new PROPERTYKEY(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
            if (store.GetValue(in key, out var value) == 0) { name = Marshal.PtrToStringUni(value.Pointer) ?? ""; PropVariantClear(ref value); }
            key = new(new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);
            if (store.GetValue(in key, out value) == 0) form = (uint)value.Pointer;
        }
        return new(id, name, form is 3 or 5);
    }

    private void Queue(Action action)
    {
        lock (_queueLock) _work = _work.ContinueWith(_ =>
        {
            try { action(); }
            catch (Exception ex) when (ex is COMException or InvalidCastException) { } // perangkatnya baru saja dicabut
        }, TaskScheduler.Default);
    }

    public void Dispose()
    {
        Queue(() => { _devices?.UnregisterEndpointNotificationCallback(_deviceEvents); Disconnect(); });
        _work.Wait(1000);
    }

    private sealed class VolumeEvents(Action<float, bool> changed) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(nint data)
        {
            changed(Marshal.PtrToStructure<float>(data + 20), Marshal.ReadInt32(data, 16) != 0);
            return 0;
        }
    }

    private sealed class DeviceEvents(Action changed) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string id, uint state) => 0;
        public int OnDeviceAdded(string id) => 0;
        public int OnDeviceRemoved(string id) => 0;
        public int OnPropertyValueChanged(string id, PROPERTYKEY key) => 0;
        public int OnDefaultDeviceChanged(int flow, int role, string? id)
        {

            if (flow == 0 && role == 1) changed();
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)] internal readonly struct PROPERTYKEY(Guid id, uint pid) { public readonly Guid Id = id; public readonly uint Pid = pid; }
    [StructLayout(LayoutKind.Sequential)] internal struct PROPVARIANT { public ushort Type, R1, R2, R3; public nint Pointer, Extra; }

    [ComImport, Guid("bcde0395-e52f-467c-8e3d-c4579291692e")] internal class MMDeviceEnumerator;

    [ComImport, Guid("a95664d2-9614-4f35-a746-de8db63617e6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint states, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice? device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("d666063f-1587-4e43-81f1-b948e807363f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore? store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(in PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("5cdf2c82-841e-4546-9722-0cf74078229a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback callback);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float level, in Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, in Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, in Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, in Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, in Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint count);
        [PreserveSig] int VolumeStepUp(in Guid context);
        [PreserveSig] int VolumeStepDown(in Guid context);
    }

    [ComImport, Guid("657804fa-d6ad-4496-8a60-352752af4f89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(nint data); }

    [ComImport, Guid("7991eec9-7e89-4d85-8390-6c703cec60c0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, uint state);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? id);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PROPERTYKEY key);
    }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT value);
}
