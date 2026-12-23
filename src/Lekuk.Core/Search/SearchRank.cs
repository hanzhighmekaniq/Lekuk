using System.Globalization;

namespace Lekuk.Core.Search;

public static class SearchRank
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    /// <returns>0 bila tidak cocok; makin besar makin cocok.</returns>
    public static int Score(string name, string query)
    {
        query = query.Trim();
        if (query.Length == 0 || name.Length == 0) return 0;
        int extra = Math.Min(99, name.Length - query.Length);
        if (Compare.Compare(name, query, Loose) == 0) return 1000;
        if (Compare.IsPrefix(name, query, Loose)) return 900 - extra;

        var words = name.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        string rest = name;
        for (int at = name.IndexOf(' '); at >= 0; at = name.IndexOf(' ', at + 1))
            if (Compare.IsPrefix(rest = name[(at + 1)..], query, Loose)) return 750 - extra;
        // Setiap kata yang diketik adalah awal salah satu kata pada nama: "vis cod" cocok dengan Visual Studio Code.
        var parts = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 1 && parts.All(p => words.Any(w => Compare.IsPrefix(w, p, Loose)))) return 650 - extra;
        if (query.Length > 1 && words.Length >= query.Length && Compare.IsPrefix(string.Concat(words.Select(w => w[0])), query, Loose)) return 550 - extra;
        if (query.Length > 1 && Compare.IndexOf(name, query, Loose) >= 0) return 350 - extra;
        return query.Length >= 3 && IsSubsequence(name, query) ? 150 - extra : 0;
    }

    private static bool IsSubsequence(string name, string query)
    {
        int at = 0;
        foreach (char c in name)
            if (at < query.Length && char.ToLowerInvariant(c) == char.ToLowerInvariant(query[at])) at++;
        return at == query.Length;
    }
}
