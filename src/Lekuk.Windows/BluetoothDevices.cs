using System.Collections.Concurrent;
using global::Windows.Devices.Enumeration;

namespace Lekuk.Windows;

/// <param name="IsAudio">Perangkat suara, yang bisa disambungkan dari sini; yang lain menyambung sendiri saat dinyalakan.</param>
public sealed record BluetoothItem(string Id, string Name, bool IsPaired, bool IsConnected, bool CanPair, bool IsAudio)
{
    /// <summary>Alamat perangkatnya, bagian terakhir identitasnya.</summary>
    public string Address => Id[(Id.LastIndexOf('-') + 1)..].Replace(":", "");
}

/// <summary>Perangkat Bluetooth yang tersanding dan yang ada di sekitar, selama dipantau. Semua event datang dari thread latar belakang.</summary>
public sealed class BluetoothDevices : IDisposable
{
    private const string Near = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\"";
    private const string Connected = "System.Devices.Aep.IsConnected", Category = "System.Devices.Aep.Category";

    private readonly ConcurrentDictionary<string, DeviceInformation> _found = new();
    private DeviceWatcher? _watcher;

    public event Action? Changed;
    public bool IsSearching { get; private set; }

    public BluetoothItem[] Items => [.. _found.Values.Select(Describe).Where(i => i.Name.Length > 0)
        // Perangkat yang memakai dua jenis Bluetooth muncul dua kali.
        .GroupBy(i => i.Name).Select(g => g.OrderByDescending(i => i.IsConnected).ThenByDescending(i => i.IsPaired).ThenByDescending(i => i.IsAudio).First())];

    public void Start()
    {
        Stop();
        _found.Clear();
        IsSearching = true;
        var watcher = _watcher = DeviceInformation.CreateWatcher(Near, [Connected, Category], DeviceInformationKind.AssociationEndpoint);
        watcher.Added += (_, d) => { _found[d.Id] = d; Tell(); };
        watcher.Updated += (_, u) => { if (_found.TryGetValue(u.Id, out var d)) { d.Update(u); Tell(); } };
        watcher.Removed += (_, u) => { _found.TryRemove(new KeyValuePair<string, DeviceInformation>(u.Id, _found.GetValueOrDefault(u.Id)!)); Tell(); };
        watcher.EnumerationCompleted += (_, _) => { if (watcher == _watcher) IsSearching = false; Tell(); };
        watcher.Start();

        void Tell() { if (watcher == _watcher) Changed?.Invoke(); }
    }

    public void Stop()
    {
        var watcher = _watcher;
        (_watcher, IsSearching) = (null, false);
        if (watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
    }

    /// <param name="ask">Menunjukkan angka penyandingan; benar bila pengguna harus mencocokkannya. Hasilnya persetujuan pengguna.</param>
    public async Task<bool> PairAsync(string id, Func<string, bool, Task<bool>> ask)
    {
        if (!_found.TryGetValue(id, out var device)) return false;
        var pairing = device.Pairing.Custom;
        pairing.PairingRequested += OnAsked;
        try
        {
            var result = await pairing.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch);
            return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException) { return false; }
        finally { pairing.PairingRequested -= OnAsked; }

        async void OnAsked(DeviceInformationCustomPairing from, DevicePairingRequestedEventArgs e)
        {
            using var wait = e.GetDeferral();
            if (e.PairingKind == DevicePairingKinds.ConfirmPinMatch) { if (await ask(e.Pin, true)) e.Accept(); }
            else
            {
                if (e.PairingKind == DevicePairingKinds.DisplayPin) _ = ask(e.Pin, false);
                e.Accept();
            }
        }
    }

    /// <summary>Menyambungkan atau memutuskan perangkat suara yang sudah tersanding.</summary>
    public async Task<bool> ConnectAsync(BluetoothItem item, bool on)
    {
        if (!await Task.Run(() => AudioLinks.Connect(item.Address, on))) return false;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(250);
            if (_found.TryGetValue(item.Id, out var now) && IsOn(now) == on) return true;
        }
        return false;
    }

    private static BluetoothItem Describe(DeviceInformation d) =>
        new(d.Id, (d.Name ?? "").Trim(), d.Pairing.IsPaired, IsOn(d), d.Pairing.CanPair, d.Properties.TryGetValue(Category, out var kind) && kind is string[] kinds && kinds.Any(k => k.StartsWith("Audio", StringComparison.OrdinalIgnoreCase) || k.StartsWith("Communication.Head", StringComparison.OrdinalIgnoreCase)));

    private static bool IsOn(DeviceInformation d) => d.Properties.TryGetValue(Connected, out var on) && on is true;
    public void Dispose() => Stop();
}
