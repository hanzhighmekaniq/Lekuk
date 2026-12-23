using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lekuk.App.Ui;

public static class Images
{
    /// <summary>Null bila data bukan gambar yang dikenali.</summary>
    public static ImageSource? Decode(byte[]? bytes, int width)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = width;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException or OverflowException) { return null; }
    }
}
