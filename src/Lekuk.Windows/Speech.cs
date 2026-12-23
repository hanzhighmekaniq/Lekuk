using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Data.Pdf;
using Windows.Media.SpeechSynthesis;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Lekuk.Windows;

/// <summary>Suara bawaan Windows; tidak memakai internet.</summary>
public static class Speech
{
    /// <summary>Ada suara terpasang untuk bahasa ini.</summary>
    public static bool Has(string language) => SpeechSynthesizer.AllVoices.Any(v => v.Language.StartsWith(language, StringComparison.OrdinalIgnoreCase));

    /// <param name="volume">0 sampai 1.</param>
    /// <returns>Rekaman WAV.</returns>
    public static async Task<byte[]> SayAsync(string text, string language, double volume = 1)
    {
        using var voice = new SpeechSynthesizer();
        voice.Options.AudioVolume = Math.Clamp(volume, 0, 1);
        if (SpeechSynthesizer.AllVoices.FirstOrDefault(v => v.Language.StartsWith(language, StringComparison.OrdinalIgnoreCase)) is { } match) voice.Voice = match;
        using var stream = await voice.SynthesizeTextToStreamAsync(text);
        return await Streams.ReadAsync(stream);
    }
}

/// <summary>Halaman PDF sebagai gambar PNG.</summary>
public sealed class PdfPages
{
    private readonly PdfDocument _document;
    private PdfPages(PdfDocument document) => _document = document;

    public int Count => (int)_document.PageCount;

    /// <summary>Melempar galat bila berkasnya rusak atau dikunci kata sandi.</summary>
    public static async Task<PdfPages> OpenAsync(string path) => new(await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(path)));

    /// <returns>Perbandingan tinggi terhadap lebar.</returns>
    public double Ratio(int index) { using var page = _document.GetPage((uint)index); return page.Size.Height / page.Size.Width; }

    public async Task<byte[]> RenderAsync(int index, int width)
    {
        using var page = _document.GetPage((uint)index);
        using var stream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, new() { DestinationWidth = (uint)width });
        return await Streams.ReadAsync(stream);
    }
}

internal static class Streams
{
    public static async Task<byte[]> ReadAsync(IRandomAccessStream stream)
    {
        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        return bytes;
    }
}
