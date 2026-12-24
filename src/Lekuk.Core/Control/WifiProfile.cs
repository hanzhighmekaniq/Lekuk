using System.Security;
using System.Text;

namespace Lekuk.Core.Control;

public enum WifiLock { Open, Enhanced, Wpa, Wpa2, Wpa3, Other }

/// <summary>Profil Wi-Fi yang diserahkan ke Windows untuk jaringan yang belum pernah dipakai.</summary>
public static class WifiProfile
{
    public static bool NeedsPassword(WifiLock kind) => kind is WifiLock.Wpa or WifiLock.Wpa2 or WifiLock.Wpa3;
    public static bool IsPassword(string text) => text.Length is >= 8 and <= 63 || text.Length == 64 && text.All(char.IsAsciiHexDigit);

    /// <param name="old">Router lama yang masih memakai TKIP.</param>
    public static string Create(string name, byte[] ssid, WifiLock kind, string password, bool old = false)
    {
        (string auth, string cipher) = kind switch
        {
            WifiLock.Open => ("open", "none"), WifiLock.Enhanced => ("OWE", "AES"), WifiLock.Wpa => ("WPAPSK", old ? "TKIP" : "AES"),
            WifiLock.Wpa2 => ("WPA2PSK", old ? "TKIP" : "AES"), WifiLock.Wpa3 => ("WPA3SAE", "AES"), _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var xml = new StringBuilder("<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">");
        xml.Append($"<name>{SecurityElement.Escape(name)}</name><SSIDConfig><SSID><hex>{Convert.ToHexString(ssid)}</hex></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode>");
        xml.Append($"<MSM><security><authEncryption><authentication>{auth}</authentication><encryption>{cipher}</encryption><useOneX>false</useOneX></authEncryption>");
        // 64 angka heksadesimal adalah kunci jadinya, bukan kata sandi.
        if (NeedsPassword(kind)) xml.Append($"<sharedKey><keyType>{(password.Length == 64 ? "networkKey" : "passPhrase")}</keyType><protected>false</protected><keyMaterial>{SecurityElement.Escape(password)}</keyMaterial></sharedKey>");
        return xml.Append("</security></MSM></WLANProfile>").ToString();
    }
}
