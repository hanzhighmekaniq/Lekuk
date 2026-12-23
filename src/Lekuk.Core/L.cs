using System.Globalization;
using System.Text.Json;

namespace Lekuk.Core;

public enum AppLanguage { Windows, Indonesian, English }

/// <summary>Terjemahan dengan teks Indonesia sebagai kunci. Teks tanpa terjemahan tampil apa adanya.</summary>
public static class L
{
    private static IReadOnlyDictionary<string, string> _map = new Dictionary<string, string>();

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("id-ID");

    public static void Use(AppLanguage language, CultureInfo windows)
    {
        bool english = language == AppLanguage.English
            || (language == AppLanguage.Windows && windows.TwoLetterISOLanguageName is not ("id" or "ms"));
        Culture = CultureInfo.GetCultureInfo(english ? "en-US" : "id-ID");
        _map = english ? Load("en") : new Dictionary<string, string>();
    }

    public static string T(string text) => _map.TryGetValue(text, out var found) ? found : text;

    public static string T(string format, params object?[] values) => string.Format(Culture, T(format), values);

    public static IReadOnlyDictionary<string, string> Load(string code)
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream($"Lekuk.Core.Bahasa.{code}.json");
        return stream is null ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
