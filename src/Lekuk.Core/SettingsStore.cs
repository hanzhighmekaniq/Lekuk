using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lekuk.Core;

public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    /// <summary>File rusak disisihkan sebagai .rusak, lalu pengaturan bawaan dipakai.</summary>
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(path)) return new();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options);
            return (settings ?? throw new JsonException("Isi kosong.")).Normalize();
        }
        catch (JsonException)
        {
            try { File.Copy(path, path + ".rusak", true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    /// <summary>Menulis lewat file sementara agar tidak pernah tersimpan setengah jadi.</summary>
    public bool TrySave(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
