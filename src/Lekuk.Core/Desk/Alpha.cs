namespace Lekuk.Core.Desk;

public static class Alpha
{
    /// <summary>Windows memberi sebagian ikon dengan warna yang belum dikalikan transparansinya; tepinya jadi bergerigi dan terang bila digambar begitu saja.</summary>
    /// <returns>Benar bila pikselnya diperbaiki.</returns>
    public static bool Premultiply(byte[] bgra)
    {
        int soft = 0, wrong = 0;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int alpha = bgra[i + 3];
            if (alpha is 0 or 255) continue;
            soft++;
            // Pada gambar yang sudah dikalikan, warna tidak mungkin melebihi alfanya; selisih kecil hanya pembulatan.
            if (Math.Max(bgra[i], Math.Max(bgra[i + 1], bgra[i + 2])) > alpha + 2) wrong++;
        }
        if (wrong == 0 || wrong < soft * 0.03) return false;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            int alpha = bgra[i + 3];
            if (alpha == 255) continue;
            for (int c = 0; c < 3; c++) bgra[i + c] = (byte)((bgra[i + c] * alpha + 127) / 255);
        }
        return true;
    }
}
