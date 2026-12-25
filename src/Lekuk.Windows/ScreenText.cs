using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Lekuk.Windows;

/// <summary>Membaca tulisan di gambar dengan pengenal teks bawaan Windows, tanpa internet.</summary>
public static class ScreenText
{
    public static int LongestSide => (int)OcrEngine.MaxImageDimension;

    /// <summary>Windows belum memasang satu pun bahasa pengenal teks.</summary>
    public static bool IsMissing => OcrEngine.AvailableRecognizerLanguages.Count == 0;

    /// <param name="pixels">BGRA, tanpa jarak di akhir baris.</param>
    public static async Task<string> ReadAsync(byte[] pixels, int width, int height)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages() ?? (IsMissing ? null : OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]));
        if (engine is null) return "";
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        var found = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, found.Lines.Select(l => Join(l.Words.Select(w => w.Text))));
    }

    // Pengenalnya memisahkan tiap huruf Jepang dan Mandarin dengan spasi.
    private static string Join(IEnumerable<string> words)
    {
        var line = new StringBuilder();
        foreach (string word in words)
        {
            if (line.Length > 0 && word.Length > 0 && !(IsDense(line[^1]) && IsDense(word[0]))) line.Append(' ');
            line.Append(word);
        }
        return line.ToString();
    }

    private static bool IsDense(char c) => c is >= '\u3000' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uFF00' and <= '\uFFEF';
}
