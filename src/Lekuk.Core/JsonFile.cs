using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lekuk.Core;

public static class JsonText
{
    /// <summary>Bentuk yang dipakai semua berkas Lekuk: rapi, dan pilihan ditulis dengan namanya.</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };
}

/// <summary>Berkas JSON kecil. Isi yang rusak disisihkan sebagai .rusak dan diganti bawaan.</summary>
public sealed class JsonFile<T>(string path) where T : class, new()
{
    public T Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonText.Options) ?? throw new JsonException("Isi kosong.")
                : new();
        }
        catch (JsonException)
        {
            try { File.Copy(path, path + ".rusak", true); }
            catch (Exception ex) when (IsDenied(ex)) { }
            return new();
        }
        catch (Exception ex) when (IsDenied(ex)) { return new(); }
    }

    /// <summary>Menulis lewat berkas sementara agar tidak pernah tersimpan setengah jadi.</summary>
    public bool TrySave(T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonText.Options));
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception ex) when (IsDenied(ex)) { return false; }
    }

    private static bool IsDenied(Exception ex) => ex is IOException or UnauthorizedAccessException;
}
