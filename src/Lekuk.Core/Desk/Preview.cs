namespace Lekuk.Core.Desk;

public enum PreviewKind { Image, Text, Document, Pdf, Media, Archive, Folder, Other }

/// <summary>Cara menampilkan pratinjau sebuah berkas.</summary>
public static class Previews
{
    private static readonly HashSet<string> Images = Set("jpg jpeg jfif png gif bmp webp tif tiff ico heic heif avif dng cr2 cr3 nef arw");
    private static readonly HashSet<string> Media = Set("mp3 wav m4a aac flac wma ogg mp4 m4v mov avi wmv mkv webm");
    private static readonly HashSet<string> Archives = Set("zip jar nupkg vsix apk epub");
    private static readonly HashSet<string> Texts = Set("txt md log csv tsv json jsonc xml yml yaml toml ini cfg conf env reg srt vtt ics vcf html htm css scss less js mjs cjs ts tsx jsx vue svelte cs csproj sln slnx xaml vb fs c h cpp hpp cc java kt kts gradle swift go rs py rb php pl lua r sql sh bash zsh ps1 psm1 bat cmd dart scala dockerfile gitignore gitattributes editorconfig properties tex svg");

    public static PreviewKind Kind(string path)
    {
        string type = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return type switch
        {
            "pdf" => PreviewKind.Pdf,
            "docx" => PreviewKind.Document,
            _ when Images.Contains(type) => PreviewKind.Image,
            _ when Media.Contains(type) => PreviewKind.Media,
            _ when Archives.Contains(type) => PreviewKind.Archive,
            _ when Texts.Contains(type) => PreviewKind.Text,
            _ => PreviewKind.Other,
        };
    }

    public static bool IsVideo(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".m4v" or ".mov" or ".avi" or ".wmv" or ".mkv" or ".webm";

    /// <summary>Teks yang ditulis untuk dibaca, bukan kode; ditampilkan dengan huruf biasa dan baris dibungkus.</summary>
    public static bool IsProse(string path) => Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".md" or ".docx" or ".srt";

    public static string Size(long bytes)
    {
        if (bytes < 1024) return Fixed(T("{0} byte", bytes));
        string[] units = [T("KB"), T("MB"), T("GB"), T("TB")];
        double value = bytes / 1024.0;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return Fixed($"{value.ToString(value >= 100 ? "0" : "0.#", Culture)} {units[unit]}");
    }

    private static HashSet<string> Set(string types) => new(types.Split(' '), StringComparer.OrdinalIgnoreCase);
}

/// <summary>Kapan layar siaga boleh muncul.</summary>
public static class StandbyRule
{
    public static readonly int[] Minutes = [0, 5, 10, 15, 30];

    /// <param name="screenInUse">Aplikasi lain meminta layar tetap menyala, misalnya saat memutar video atau presentasi.</param>
    /// <param name="busy">Lekuk sendiri sedang dipakai, misalnya prompter yang berjalan.</param>
    public static bool IsDue(int minutes, TimeSpan idle, bool fullscreen, bool screenInUse, bool busy) =>
        minutes > 0 && idle >= TimeSpan.FromMinutes(minutes) && !fullscreen && !screenInUse && !busy;
}
