using System.Xml.Linq;
using Lekuk.Core.Control;

namespace Lekuk.Tests;

public class WifiProfileTests
{
    private static readonly XNamespace W = "http://www.microsoft.com/networking/WLAN/profile/v1";
    private static string? Value(string xml, string name) => XDocument.Parse(xml).Descendants(W + name).FirstOrDefault()?.Value;

    [Fact]
    public void Nama_dan_kata_sandi_bertanda_khusus_tetap_utuh()
    {
        string xml = WifiProfile.Create("Rumah <A> & B", "Rumah <A> & B"u8.ToArray(), WifiLock.Wpa2, "a<b>&\"c'12");
        Assert.Equal("Rumah <A> & B", Value(xml, "name"));
        Assert.Equal("a<b>&\"c'12", Value(xml, "keyMaterial"));
        Assert.Equal(Convert.ToHexString("Rumah <A> & B"u8), Value(xml, "hex"));
        Assert.Equal(("WPA2PSK", "AES", "passPhrase"), (Value(xml, "authentication"), Value(xml, "encryption"), Value(xml, "keyType")));
    }

    [Theory]
    [InlineData(WifiLock.Open, "open", "none")]
    [InlineData(WifiLock.Enhanced, "OWE", "AES")]
    public void Jaringan_terbuka_tidak_membawa_kunci(WifiLock kind, string auth, string cipher)
    {
        string xml = WifiProfile.Create("Kafe", "Kafe"u8.ToArray(), kind, "");
        Assert.Equal((auth, cipher, null), (Value(xml, "authentication"), Value(xml, "encryption"), Value(xml, "keyMaterial")));
    }

    [Fact]
    public void Kunci_jadi_dan_router_lama_dikenali()
    {
        string key = new('a', 64);
        Assert.Equal("networkKey", Value(WifiProfile.Create("R", "R"u8.ToArray(), WifiLock.Wpa3, key), "keyType"));
        Assert.Equal("TKIP", Value(WifiProfile.Create("R", "R"u8.ToArray(), WifiLock.Wpa, "12345678", true), "encryption"));
        Assert.False(WifiProfile.IsPassword("1234567"));
        Assert.True(WifiProfile.IsPassword("12345678"));
        Assert.False(WifiProfile.IsPassword(new string('z', 64)));
    }
}
