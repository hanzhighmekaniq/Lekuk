using System.Data.OleDb;

namespace Lekuk.Windows;

/// <summary>Mencari nama berkas lewat indeks Windows Search. Tidak ada isi berkas yang dibaca.</summary>
public static class FileSearch
{
    /// <returns>Alamat lengkap berkas yang masih ada, yang terakhir diubah lebih dulu; kosong bila pengindeksan dimatikan.</returns>
    public static IReadOnlyList<string> Find(string query, int limit)
    {
        var words = query.Split([' ', '"', '*', '\''], StringSplitOptions.RemoveEmptyEntries).Select(w => w.Replace("'", "")).ToList();
        if (words.Count == 0) return [];
        string contains = string.Join(" AND ", words.Select(w => $"\"{w}*\""));
        try
        {
            using var connection = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT TOP {limit * 4} System.ItemUrl FROM SYSTEMINDEX WHERE SCOPE='file:' AND CONTAINS(System.FileName, '{contains}') ORDER BY System.DateModified DESC";
            command.CommandTimeout = 3;
            using var reader = command.ExecuteReader();
            var found = new List<string>();
            while (found.Count < limit && reader.Read()) if (reader.GetValue(0) is string url && PathOf(url) is { } path && Exists(path)) found.Add(path);
            return found;
        }
        catch (Exception ex) when (ex is OleDbException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return []; }
    }

    // System.ItemPathDisplay diterjemahkan ke bahasa Windows, misalnya C:\Pengguna, jadi tidak selalu bisa dibuka. Bentuk alamat ini file:C:/Users/a.txt atau file://server/a.txt, tanpa penyandian.
    private static string? PathOf(string url) => url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? url[5..].Replace('/', '\\') : null;

    // Indeksnya masih memuat berkas yang sudah dihapus. Folder jaringan tidak diperiksa karena bisa lama menjawab.
    private static bool Exists(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) || Path.Exists(path);
}
