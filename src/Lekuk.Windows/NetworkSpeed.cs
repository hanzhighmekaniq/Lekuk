using System.Diagnostics;
using System.Net.NetworkInformation;

namespace Lekuk.Windows;

/// <summary>Kecepatan internet dalam byte per detik, dari penghitung kartu jaringan yang sedang dipakai.</summary>
public sealed class NetworkSpeed : IDisposable
{
    private NetworkInterface? _card;
    private (long Down, long Up)? _last;
    private long _at;
    private volatile bool _stale = true;

    public NetworkSpeed() => NetworkChange.NetworkAddressChanged += OnChanged;

    public (double Down, double Up)? Sample()
    {
        if (_stale)
        {
            _stale = false;
            _last = null;
            _card = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0);
        }
        if (_card is null) return null;
        try
        {
            var stats = _card.GetIPStatistics();
            var now = (stats.BytesReceived, stats.BytesSent);
            double seconds = Stopwatch.GetElapsedTime(_at).TotalSeconds;
            var before = _last;
            (_last, _at) = (now, Stopwatch.GetTimestamp());
            return before is { } b && seconds > 0.2 ? (Math.Max(0, now.BytesReceived - b.Down) / seconds, Math.Max(0, now.BytesSent - b.Up) / seconds) : null;
        }
        catch (NetworkInformationException) { _stale = true; return null; }
    }

    private void OnChanged(object? sender, EventArgs e) => _stale = true;
    public void Dispose() => NetworkChange.NetworkAddressChanged -= OnChanged;
}
