using Lekuk.Core.Daily;

namespace Lekuk.Core.Widgets;

public enum WidgetKind { Overview, Clock, Date, Weather, Water, Prayer, Music, Tasks, Note, Battery, Gallery, Calendar, Timer, System, WorldClock, Shortcuts, Moon }
public enum WidgetSize { Small, Wide, Tall, Large }

/// <summary>Kartu kecil di desktop.</summary>
/// <param name="X">Jarak dari tepi kiri area kerja monitornya, dalam satuan tampilan.</param>
public sealed record Widget(string Id, WidgetKind Kind, WidgetSize Size, double X, double Y)
{
    /// <summary>Nama perangkat monitor; kosong berarti monitor utama.</summary>
    public string Monitor { get; init; } = "";
    /// <summary>Warna kartu; kosong berarti mengikuti tema.</summary>
    public string Color { get; init; } = "";
    public long Note { get; init; }
    public string Folder { get; init; } = "";
    public Place[] Cities { get; init; } = [];
    public ShortcutItem[] Items { get; init; } = [];
}

public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public bool Overlaps(Box other, double gap) =>
        X < other.X + other.Width + gap && other.X < X + Width + gap && Y < other.Y + other.Height + gap && other.Y < Y + Height + gap;
}

/// <summary>Ukuran dan penempatan widget. Semua ukuran pas dengan kelipatan grid, jadi widget yang bersebelahan berjarak sama.</summary>
public static class WidgetGrid
{
    public const double Cell = 44, Gap = 8;
    private const double Short = 4 * Cell - Gap, Long = 8 * Cell - Gap;

    public static (double Width, double Height) Size(WidgetSize size) => size switch
    {
        WidgetSize.Wide => (Long, Short), WidgetSize.Tall => (Short, Long), WidgetSize.Large => (Long, Long), _ => (Short, Short),
    };

    public static Box Bounds(this Widget w) => Size(w.Size) is var (width, height) ? new(w.X, w.Y, width, height) : default;

    /// <summary>Widget yang tampil utuh di halaman Hari ini tanpa perlu diatur dulu.</summary>
    public static readonly WidgetKind[] ForNotch =
        [WidgetKind.Weather, WidgetKind.Prayer, WidgetKind.WorldClock, WidgetKind.Moon, WidgetKind.Water, WidgetKind.Tasks, WidgetKind.Battery, WidgetKind.System, WidgetKind.Timer, WidgetKind.Date, WidgetKind.Music];

    /// <summary>Ukuran yang tersedia; yang pertama adalah bawaannya.</summary>
    public static WidgetSize[] Sizes(WidgetKind kind) => kind switch
    {
        WidgetKind.Clock => [WidgetSize.Wide, WidgetSize.Large],
        WidgetKind.Overview => [WidgetSize.Wide, WidgetSize.Small],
        WidgetKind.Weather or WidgetKind.Tasks or WidgetKind.Calendar => [WidgetSize.Small, WidgetSize.Wide, WidgetSize.Large],
        WidgetKind.Note or WidgetKind.Gallery => [WidgetSize.Small, WidgetSize.Wide, WidgetSize.Tall, WidgetSize.Large],
        _ => [WidgetSize.Small, WidgetSize.Wide],
    };

    public static bool TakesColor(WidgetKind kind) => kind is WidgetKind.Note or WidgetKind.Date or WidgetKind.Tasks;

    /// <summary>Posisi yang pasti terlihat di dalam area kerja; bila diminta, dirapatkan ke grid atau ke tepi terdekat.</summary>
    public static (double X, double Y) Place(double x, double y, WidgetSize size, double areaWidth, double areaHeight, double margin, bool snap)
    {
        var (width, height) = Size(size);
        return (Axis(x, width, areaWidth), Axis(y, height, areaHeight));

        double Axis(double at, double length, double area)
        {
            double last = Math.Max(margin, area - margin - length);
            at = Math.Clamp(at, Math.Min(margin, last), last);
            if (!snap) return at;
            double onGrid = margin + Math.Round((at - margin) / Cell) * Cell;
            // Lebar layar jarang pas kelipatan grid, jadi tepi kanan dan bawah juga menjadi tempat merapat.
            return onGrid > last || Math.Abs(at - last) < Math.Abs(at - onGrid) ? last : onGrid;
        }
    }

    /// <summary>
    /// Menggeser widget setelah jarak tepinya diubah. Tiap widget mengikuti grid asalnya, dari kiri atau dari kanan;
    /// yang ditaruh bebas hanya dijaga supaya tidak lebih dekat ke tepi.
    /// </summary>
    public static Widget[] Shift(Widget[] widgets, double before, double after, Func<Widget, (double Width, double Height)> area)
    {
        var moved = new List<Widget>();
        var old = widgets.ToDictionary(w => w.Id, w => w.Bounds());
        foreach (var w in widgets)
        {
            var (width, height) = Size(w.Size);
            var (areaWidth, areaHeight) = area(w);
            var (x, y) = Place(Axis(w.X, width, areaWidth), Axis(w.Y, height, areaHeight), w.Size, areaWidth, areaHeight, after, false);
            var others = moved.Where(o => o.Monitor == w.Monitor).ToList();
            // Kolomnya bisa jadi tidak muat lagi. Yang memang ditumpuk pengguna dibiarkan.
            if (others.Any(o => o.Bounds().Overlaps(new(x, y, width, height), 0) && !old[o.Id].Overlaps(old[w.Id], 0))) (x, y) = FindFree(others, w.Size, areaWidth, areaHeight, after);
            moved.Add(w with { X = x, Y = y });
        }
        return [.. moved];

        double Axis(double at, double length, double space)
        {
            bool first = OnGrid(at - before), last = OnGrid(space - before - length - at);
            if (first && last) first = at + length / 2 <= space / 2;
            return first ? at + after - before : last ? at + before - after : at;
        }

        static bool OnGrid(double distance) => Math.Abs(distance - Math.Round(distance / Cell) * Cell) < 0.6;
    }

    /// <summary>Tempat kosong pertama, dari kanan atas ke bawah lalu ke kiri; ikon desktop biasanya di kiri.</summary>
    public static (double X, double Y) FindFree(IEnumerable<Widget> others, WidgetSize size, double areaWidth, double areaHeight, double margin)
    {
        var taken = others.Select(o => o.Bounds()).ToList();
        var (width, height) = Size(size);
        for (double x = areaWidth - margin - width; x >= margin; x -= Cell)
            for (double y = margin; y + height <= areaHeight - margin; y += Cell)
                if (!taken.Any(t => t.Overlaps(new(x, y, width, height), Gap - 0.5))) return (x, y);
        return (Math.Max(margin, areaWidth - margin - width), margin);
    }

    /// <summary>Menyusun ulang semua widget dari pojok kanan atas.</summary>
    public static Widget[] Arrange(IEnumerable<Widget> widgets, double areaWidth, double areaHeight, double margin)
    {
        var placed = new List<Widget>();
        foreach (var w in widgets)
        {
            var (x, y) = FindFree(placed, w.Size, areaWidth, areaHeight, margin);
            placed.Add(w with { X = x, Y = y, Monitor = "" });
        }
        return [.. placed];
    }
}
