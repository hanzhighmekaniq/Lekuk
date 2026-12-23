using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    /// <summary>Mengisi propertinya satu per satu. Nilai yang tidak dikenal, misalnya dari versi lain, dilewati tanpa membuang yang lainnya.</summary>
    public static void Fill(object target, JsonObject body, Func<string, bool>? wanted = null)
    {
        foreach (var property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite || wanted?.Invoke(property.Name) == false || !body.TryGetPropertyValue(property.Name, out var value) || value is null) continue;
            try { if (value.Deserialize(property.PropertyType, Options) is { } read) property.SetValue(target, read); }
            catch (JsonException) { }
        }
    }
}

/// <summary>Berkas JSON kecil. Berkas yang rusak disisihkan sebagai .rusak; isinya yang masih terbaca tetap dipakai, sisanya diganti bawaan.</summary>
public sealed class JsonFile<T>(string path) where T : class, new()
{
    public T Load()
    {
        string? text = null;
        try
        {
            text = Patient(20, () => File.Exists(path) ? File.ReadAllText(path) : null);
            return text is null ? new() : JsonSerializer.Deserialize<T>(text, JsonText.Options) ?? throw new JsonException("Isi kosong.");
        }
        catch (JsonException)
        {
            try { File.Copy(path, path + ".rusak", true); }
            catch (Exception ex) when (IsDenied(ex)) { }
            var rest = new T();
            try { if (JsonNode.Parse(text!) is JsonObject body) JsonText.Fill(rest, body); }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { }
            return rest;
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
            byte[] text = JsonSerializer.SerializeToUtf8Bytes(value, JsonText.Options);
            return Patient(6, () =>
            {
                using (var stream = new FileStream(temp, FileMode.Create))
                {
                    stream.Write(text);
                    stream.Flush(true); // sampai ke disk dulu, supaya listrik padam tidak menyisakan berkas kosong
                }
                File.Move(temp, path, true);
                return true;
            });
        }
        catch (Exception ex) when (IsDenied(ex)) { return false; }
    }

    // Pemindai virus atau pencadangan bisa memegang berkasnya sebentar.
    private static TResult Patient<TResult>(int attempts, Func<TResult> work)
    {
        for (int i = 1; ; i++)
            try { return work(); }
            catch (Exception ex) when (i < attempts && IsDenied(ex)) { Thread.Sleep(20 * i); }
    }

    private static bool IsDenied(Exception ex) => ex is IOException or UnauthorizedAccessException;
}
