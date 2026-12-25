namespace Lekuk.Core.Docking;

/// <summary>Letak ikon di Dock. Titik di bawah mouse tidak pernah bergeser, jadi ikon yang dituju tidak lari.
/// Dock yang menempel di kiri atau kanan melebar ke satu arah saja; di sana posisi mouse dihitung balik lebih dulu.</summary>
public static class DockMath
{
    /// <summary>Jangkauan pembesaran di kiri dan kanan mouse, dalam lebar ikon.</summary>
    public const double Reach = 2.6;

    public readonly record struct Slot(double Left, double Width, double Scale);

    /// <param name="widths">Lebar dasar tiap isi; pemisah lebih sempit daripada ikon.</param>
    /// <param name="mouse">Posisi mouse pada susunan dasar, sebelum dibesarkan.</param>
    /// <param name="magnify">Skala terbesar; 1 berarti tanpa pembesaran.</param>
    /// <param name="strength">0 sampai 1, untuk peralihan halus saat mouse masuk dan keluar.</param>
    /// <param name="place">Sisi yang tidak ikut melebar.</param>
    public static Slot[] Layout(IReadOnlyList<double> widths, double size, double gap, double mouse, double magnify, double strength, DockPlace place = DockPlace.Center, Slot[]? reuse = null)
    {
        if (place != DockPlace.Center && strength > 0 && magnify > 1) mouse = Undo(widths, size, gap, mouse, magnify, strength, place);
        var slots = reuse?.Length == widths.Count ? reuse : new Slot[widths.Count];
        double left = 0, before = 0, extra = 0;
        for (int i = 0; i < widths.Count; i++)
        {
            double scale = 1 + (magnify - 1) * strength * Near(Math.Abs(left + widths[i] / 2 - mouse) / size);
            double grown = widths[i] * (scale - 1);
            if (mouse >= left + widths[i]) before += grown;
            else if (mouse > left) before += grown * (mouse - left) / widths[i];
            slots[i] = new(left + extra, widths[i] * scale, scale);
            extra += grown;
            left += widths[i] + gap;
        }
        double shift = place switch { DockPlace.Left => 0, DockPlace.Right => -extra, _ => -before };
        for (int i = 0; i < slots.Length; i++) slots[i] = slots[i] with { Left = slots[i].Left + shift };
        return slots;
    }

    // Mencari titik pada susunan dasar yang setelah dibesarkan jatuh tepat di bawah mouse.
    private static double Undo(IReadOnlyList<double> widths, double size, double gap, double mouse, double magnify, double strength, DockPlace place)
    {
        double most = widths.Count * size * magnify, low = mouse - most, high = mouse + most;
        for (int n = 0; n < 40; n++)
        {
            double middle = (low + high) / 2, left = 0, before = 0, extra = 0;
            for (int i = 0; i < widths.Count; i++)
            {
                double grown = widths[i] * (magnify - 1) * strength * Near(Math.Abs(left + widths[i] / 2 - middle) / size);
                before += middle >= left + widths[i] ? grown : middle > left ? grown * (middle - left) / widths[i] : 0;
                extra += grown;
                left += widths[i] + gap;
            }
            if (middle + (place == DockPlace.Left ? before : before - extra) < mouse) low = middle; else high = middle;
        }
        return (low + high) / 2;
    }

    /// <summary>Tambahan lebar terbesar yang mungkin terjadi, untuk menyiapkan ukuran jendela.</summary>
    public static double MostExtra(IReadOnlyList<double> widths, double size, double gap, double magnify)
    {
        double most = 0, left = 0;
        foreach (double width in widths)
        {
            most = Math.Max(most, Layout(widths, size, gap, left + width / 2, magnify, 1).Sum(s => s.Width) - widths.Sum());
            left += width + gap;
        }
        return most;
    }

    /// <summary>Isi di bawah mouse, atau -1. Celah antar ikon dihitung milik ikon terdekat supaya tidak ada titik mati.</summary>
    public static int Hit(IReadOnlyList<Slot> slots, double x, double gap)
    {
        for (int i = 0; i < slots.Count; i++)
            if (x >= slots[i].Left - gap / 2 && x < slots[i].Left + slots[i].Width + gap / 2) return i;
        return -1;
    }

    /// <summary>Tempat baru saat ikon digeser: jumlah isi yang titik tengahnya sudah dilewati.</summary>
    public static int DropIndex(IReadOnlyList<double> widths, double gap, double x)
    {
        double left = 0;
        for (int i = 0; i < widths.Count; i++)
        {
            if (x < left + widths[i] / 2) return i;
            left += widths[i] + gap;
        }
        return widths.Count;
    }

    /// <summary>Tempat celah berikutnya, atau wadah yang ditunjuk, saat ikon digeser.</summary>
    /// <remarks>Dihitung dari letak yang terlihat, termasuk celahnya, supaya isi lain tidak lari dari mouse.</remarks>
    /// <param name="open">Lebar tiap isi, dengan celahnya di urutan <paramref name="at"/>.</param>
    /// <param name="holds">Apakah isi pada urutan itu bisa menampung ikon; hanya bagian tengahnya yang menampung.</param>
    public static (int Gap, int Into) Drag(IReadOnlyList<double> open, double gap, int at, double x, Func<int, bool> holds)
    {
        double left = 0;
        int next = at;
        for (int i = 0; i < open.Count; i++)
        {
            double middle = left + open[i] / 2;
            left += open[i] + gap;
            if (i == at) continue;
            int item = i < at ? i : i - 1;
            double inside = holds(item) ? open[i] * Holding : 0;
            if (inside > 0 && Math.Abs(x - middle) <= inside) return (at, item);
            if (i < at && x < middle - inside) return (i, -1);
            if (i > at && x > middle + inside) next = i;
        }
        return (next, -1);
    }

    private const double Holding = 0.32;

    private static double Near(double distance) => distance >= Reach ? 0 : Math.Pow(Math.Cos(distance / Reach * Math.PI / 2), 2);
}
