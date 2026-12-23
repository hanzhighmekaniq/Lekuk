using global::Windows.Devices.Radios;
using global::Windows.Networking.Connectivity;
using global::Windows.Networking.NetworkOperators;

namespace Lekuk.Windows;

/// <param name="Bars">Kekuatan sinyal Wi-Fi 0 sampai 5, null bila bukan Wi-Fi.</param>
public sealed record NetworkState(bool Online, string Name, bool IsWifi, int? Bars);

/// <summary>Null berarti perangkatnya tidak ada.</summary>
public sealed record RadioStates(bool? Wifi, bool? Bluetooth);

/// <summary>Wi-Fi, Bluetooth, dan hotspot. Semua event datang dari thread latar belakang.</summary>
public sealed class Connections : IDisposable
{
    private Radio? _wifi, _bluetooth;

    public event Action? Changed;

    public async Task StartAsync()
    {
        NetworkInformation.NetworkStatusChanged += OnNetwork;
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return;
            foreach (var radio in await Radio.GetRadiosAsync())
            {
                if (radio.Kind == RadioKind.WiFi) _wifi ??= radio;
                else if (radio.Kind == RadioKind.Bluetooth) _bluetooth ??= radio;
                else continue;
                radio.StateChanged += (_, _) => Changed?.Invoke();
            }
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { }
    }

    public RadioStates Radios => new(IsOn(_wifi), IsOn(_bluetooth));

    public Task<bool> SetWifiAsync(bool on) => SetAsync(_wifi, on);
    public Task<bool> SetBluetoothAsync(bool on) => SetAsync(_bluetooth, on);

    public static NetworkState Read()
    {
        try
        {
            if (NetworkInformation.GetInternetConnectionProfile() is not { } p) return new(false, "", false, null);
            return new(p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess, p.ProfileName ?? "", p.IsWlanConnectionProfile, p.GetSignalBars());
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException) { return new(false, "", false, null); }
    }

    /// <returns>Null bila komputer ini tidak bisa membagikan sambungannya sekarang.</returns>
    public static bool? ReadHotspot()
    {
        try { return Hotspot()?.TetheringOperationalState is { } state ? state is TetheringOperationalState.On or TetheringOperationalState.InTransition : null; }
        catch (Exception ex) when (IsRefused(ex)) { return null; }
    }

    public static async Task<bool> SetHotspotAsync(bool on)
    {
        try
        {
            if (Hotspot() is not { } manager) return false;
            var result = on ? await manager.StartTetheringAsync() : await manager.StopTetheringAsync();
            return result.Status == TetheringOperationStatus.Success;
        }
        catch (Exception ex) when (IsRefused(ex)) { return false; }
    }

    private static NetworkOperatorTetheringManager? Hotspot()
    {
        var profile = NetworkInformation.GetInternetConnectionProfile();
        return profile is not null && NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile) == TetheringCapability.Enabled
            ? NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile) : null;
    }

    private static async Task<bool> SetAsync(Radio? radio, bool on)
    {
        try { return radio is not null && await radio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
        catch (Exception ex) when (IsRefused(ex)) { return false; }
    }

    private static bool? IsOn(Radio? radio) => radio is null ? null : radio.State == RadioState.On;
    private static bool IsRefused(Exception ex) => ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or ArgumentException or InvalidOperationException;
    private void OnNetwork(object sender) => Changed?.Invoke();
    public void Dispose() => NetworkInformation.NetworkStatusChanged -= OnNetwork;
}
