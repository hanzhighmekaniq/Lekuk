using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Lekuk.Core;

namespace Lekuk.Tests;

/// <summary>Kelengkapan berkas terjemahan, supaya teks baru di kode tidak diam-diam tampil dalam bahasa Indonesia.</summary>
public class TranslationTests
{
    // Nama yang sama di semua bahasa, jadi tidak perlu ada di berkas terjemahan.
    private static readonly HashSet<string> Names =
        ["HanzDeck", "Claude", "Gemini", "OpenAI", "OpenRouter", "CPU", "GPU", "RAM", "ISNA", "Wi-Fi", "Bluetooth", "Windows", "Claude Code", "File Explorer", "Spotify", "GPT", "Bahasa Indonesia", "Bahasa Melayu"];

    public static TheoryData<string> Codes() => [.. L.Available.Select(l => l.Code).Where(c => c != "id")];

    [Theory]
    [MemberData(nameof(Codes))]
    public void Terjemahan_lengkap_dan_sah(string code)
    {
        var english = L.Load("en");
        var map = L.Load(code);
        Assert.Empty(english.Keys.Except(map.Keys));
        Assert.Empty(map.Keys.Except(english.Keys));

        var wrong = new List<string>();
        foreach (var (key, text) in map)
        {
            string[] forms = text.Split(L.Plurals);
            if (forms.Length != 1 && forms.Length != L.PluralForms(code)) wrong.Add($"{key}: {forms.Length} bentuk");
            if (forms.Any(string.IsNullOrWhiteSpace)) wrong.Add($"{key}: kosong");
            if (IsDatePattern(key))
            {
                string shown = new DateTime(2026, 12, 24).ToString(text, CultureInfo.GetCultureInfo("en-US"));
                if (key.Contains("yyyy") != shown.Contains("2026") || !shown.Contains(key.StartsWith("MMMM") ? "December" : "24")) wrong.Add($"{key}: pola \"{text}\" menjadi {shown}");
                continue;
            }
            int[] expected = Places(key);
            foreach (string form in forms)
            {
                int[] actual = Places(form);
                // Bentuk jamak boleh tanpa angkanya, misalnya "satu hari" dan "dua hari" dalam bahasa Arab.
                if (forms.Length > 1 ? actual.Except(expected).Any() || expected.Where(p => p > 0).Except(actual).Any() : !actual.SequenceEqual(expected)) wrong.Add($"{key}: isian {form}");
                else string.Format(CultureInfo.InvariantCulture, form, [.. expected.Select(object (_) => 7), .. new object[10]]);
            }
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public void Semua_teks_di_kode_punya_terjemahan()
    {
        var known = L.Load("en").Keys.Concat(Names).ToHashSet();
        string source = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src");
        var missing = new SortedSet<string>();
        foreach (string file in Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file), path = file.Replace('\\', '/');
            if (path.Contains("/obj/") || path.Contains("/bin/") || name is "Diagnostics.cs" or "DockSamples.cs" or "SampleData.cs" || Path.GetExtension(name) is not (".cs" or ".xaml")) continue;
            string code = File.ReadAllText(file);
            var found = name.EndsWith(".xaml")
                ? Regex.Matches(code, @"\{ui:T\s+'((?:[^'\\]|\\.)*)'\}").Select(m => Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1").Replace("&quot;", "\"").Replace("&#x0a;", "\n").Replace("&amp;", "&"))
                : Regex.Matches(code, @"(?<![\w.])(?:L\.)?(?:T|Header|Note|Choice|Range|Toggle|Action|Entry)\(\s*""((?:[^""\\]|\\.)*)""").Select(m => Regex.Unescape(m.Groups[1].Value));
            foreach (string text in found) if (text.Any(char.IsLetter) && !known.Contains(text)) missing.Add($"{name}: {text}");
        }
        Assert.Empty(missing);
    }

    private static bool IsDatePattern(string key) => key.Length > 3 && key.All(c => "dMy ,".Contains(c));
    private static int[] Places(string text) => [.. Regex.Matches(text, @"\{(\d)(?::[^}]*)?\}").Select(m => int.Parse(m.Groups[1].Value)).Distinct().Order()];
    private static string ThisFile([CallerFilePath] string path = "") => path;
}
