namespace Lekuk.Core;

/// <summary>Hitungan untuk daftar yang diurutkan dengan menggeser barisnya.</summary>
public static class Reorder
{
    /// <summary>Tempat baris yang sedang digeser. Baris lain dilewati begitu tepi yang digeser melampaui tengahnya.</summary>
    /// <param name="heights">Tinggi semua baris menurut urutan sekarang.</param>
    /// <param name="shift">Jarak geser dari tempat asalnya; negatif berarti ke atas.</param>
    public static int Slot(IReadOnlyList<double> heights, int from, double shift)
    {
        int slot = from;
        double passed = 0;
        int step = shift < 0 ? -1 : 1;
        for (int i = from + step; i >= 0 && i < heights.Count; i += step)
        {
            if (Math.Abs(shift) <= passed + heights[i] / 2) break;
            passed += heights[i];
            slot = i;
        }
        return slot;
    }

    /// <summary>Jarak dari tempat asal ke tempat baru.</summary>
    public static double Travel(IReadOnlyList<double> heights, int from, int to) =>
        to > from ? heights.Skip(from + 1).Take(to - from).Sum() : -heights.Skip(to).Take(from - to).Sum();

    public static void Move<T>(List<T> list, int from, int to)
    {
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(Math.Clamp(to, 0, list.Count), item);
    }
}
