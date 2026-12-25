using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Widgets;

namespace Lekuk.App.Widgets;

public static class WidgetText
{
    public static string Name(WidgetKind kind) => kind switch
    {
        WidgetKind.Overview => "Jam dan baterai", WidgetKind.Clock => "Jam besar", WidgetKind.Date => "Tanggal", WidgetKind.Weather => "Cuaca",
        WidgetKind.Water => "Air minum", WidgetKind.Prayer => "Waktu ibadah", WidgetKind.Music => "Musik", WidgetKind.Tasks => "Tugas",
        WidgetKind.Note => "Catatan", WidgetKind.Battery => "Baterai", WidgetKind.Gallery => "Galeri foto", WidgetKind.Calendar => "Kalender",
        WidgetKind.Timer => "Timer", WidgetKind.System => "Sistem", WidgetKind.WorldClock => "Jam dunia", WidgetKind.Moon => "Fase bulan", _ => "Pintasan",
    };

    public static string Name(WidgetSize size) => size switch
    {
        WidgetSize.Small => "Kecil", WidgetSize.Wide => "Lebar", WidgetSize.Tall => "Tinggi", _ => "Besar",
    };
}

/// <summary>Isi satu widget. Dibaca ulang tiap detik, jadi hanya bagian yang berubah yang digambar lagi.</summary>
public abstract class WidgetView : Grid
{
    protected AppServices App { get; private set; } = null!;
    protected Widget Widget { get; private set; } = null!;
    /// <summary>Meminta jendelanya siap menerima ketikan.</summary>
    public Action<TextBox> Edit { get; set; } = _ => { };

    /// <summary>Halaman notch yang dibuka saat widget diklik.</summary>
    public virtual NotchPage? Page => null;
    public virtual bool HasSurface => true;
    /// <summary>Isi widget bisa dipilih pengguna, misalnya kota atau folder foto.</summary>
    public virtual bool CanConfigure => false;

    /// <summary>Menghubungkan widget ke catatan yang baru dibuat tanpa membangun ulang tampilannya.</summary>
    protected void Adopt(long note) => Widget = Widget with { Note = note };

    protected bool IsSmall => Widget.Size == WidgetSize.Small;
    protected bool IsLarge => Widget.Size == WidgetSize.Large;

    protected abstract void Build();
    public abstract void Refresh();
    /// <returns>Benar bila klik sudah dipakai widgetnya sendiri.</returns>
    public virtual bool OnTap() => false;
    public virtual void OnEditEnd() { }
    public virtual void Configure(Window owner) { }

    public static WidgetView Create(AppServices app, Widget widget)
    {
        WidgetView view = widget.Kind switch
        {
            WidgetKind.Overview => new OverviewWidget(), WidgetKind.Clock => new ClockWidget(), WidgetKind.Date => new DateWidget(),
            WidgetKind.WorldClock => new WorldClockWidget(), WidgetKind.Timer => new TimerWidget(),
            WidgetKind.Weather => new WeatherWidget(), WidgetKind.Water => new WaterWidget(), WidgetKind.Prayer => new PrayerWidget(),
            WidgetKind.Tasks => new TasksWidget(), WidgetKind.Calendar => new CalendarWidget(), WidgetKind.Note => new NoteWidget(),
            WidgetKind.Music => new MusicWidget(), WidgetKind.Gallery => new GalleryWidget(),
            WidgetKind.Battery => new BatteryWidget(), WidgetKind.System => new SystemWidget(), WidgetKind.Moon => new MoonWidget(), _ => new ShortcutsWidget(),
        };
        (view.App, view.Widget) = (app, widget);
        view.Margin = new Thickness(18, 16, 18, 16);
        view.Build();
        return view;
    }

    protected Brush Paint(string key) => (Brush)FindResource(key);

    protected static TextBlock Dim(string text = "", double size = 13) => Make.Text(text, "Dim", size);

    protected static TextBlock Bold(double size, string text = "") => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Angka besar dengan tinggi baris yang rapat dan lebar angka yang tetap.</summary>
    protected static TextBlock Digits(double size)
    {
        var text = Bold(size);
        (text.LineHeight, text.LineStackingStrategy) = (Math.Round(size * 1.08), LineStackingStrategy.BlockLineHeight);
        text.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        return text;
    }

    protected static StackPanel Stack(params UIElement[] items)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var item in items) stack.Children.Add(item);
        return stack;
    }

    protected static StackPanel Line(params UIElement[] items)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var item in items) line.Children.Add(item);
        return line;
    }

    protected static T At<T>(T element, HorizontalAlignment x, VerticalAlignment y, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
    {
        (element.HorizontalAlignment, element.VerticalAlignment, element.Margin) = (x, y, new Thickness(left, top, right, bottom));
        return element;
    }

    protected static T Inset<T>(T element, double left, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    /// <summary>Kolom kiri selebar <paramref name="left"/>, sisanya untuk kolom kanan.</summary>
    protected void Columns(double left, FrameworkElement first, FrameworkElement second, double gap = 16)
    {
        ColumnDefinitions.Add(new() { Width = new GridLength(left) });
        ColumnDefinitions.Add(new());
        SetColumn(second, 1);
        second.Margin = new Thickness(gap, second.Margin.Top, second.Margin.Right, second.Margin.Bottom);
        Children.Add(first);
        Children.Add(second);
    }

    /// <summary>Kalimat penjelas saat belum ada isi.</summary>
    protected static TextBlock Hint(string text)
    {
        var hint = Dim(text);
        (hint.TextWrapping, hint.TextTrimming) = (TextWrapping.Wrap, TextTrimming.None);
        return hint;
    }
}
