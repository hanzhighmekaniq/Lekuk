namespace Lekuk.Core;

/// <summary>Jeda sebelum mencoba lagi setelah gagal: sebentar dulu, lalu dua kali lipat sampai batasnya.</summary>
public static class Backoff
{
    /// <param name="failures">Berapa kali gagal berturut-turut; 0 berarti berhasil.</param>
    public static TimeSpan After(int failures, TimeSpan usual) =>
        failures <= 0 ? usual : TimeSpan.FromMinutes(Math.Min(usual.TotalMinutes, Math.Pow(2, Math.Min(failures, 12) - 1)));
}
