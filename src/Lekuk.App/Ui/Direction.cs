using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Lekuk.Core;

namespace Lekuk.App.Ui;

/// <summary>Susunan dari kanan ke kiri untuk bahasa Arab.</summary>
public static class Direction
{
    public static FlowDirection Reading => L.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>Tersusun mengikuti arah baca bahasanya.</summary>
    public static T Reads<T>(this T element) where T : FrameworkElement
    {
        element.FlowDirection = Reading;
        return element;
    }

    /// <summary>Selalu dari kiri. Foto dan grafik yang digambar sendiri akan tercermin bila ikut dibalik.</summary>
    public static T Drawn<T>(this T element) where T : FrameworkElement
    {
        element.FlowDirection = FlowDirection.LeftToRight;
        return element;
    }

    /// <summary>Arah baca menurut isinya; tanpa huruf, mengikuti bahasa tampilan.</summary>
    public static FlowDirection Of(string? text) => L.ReadsRightToLeft(text ?? "") switch { true => FlowDirection.RightToLeft, false => FlowDirection.LeftToRight, _ => Reading };

    /// <summary>Untuk isi milik pengguna, misalnya judul lagu atau catatan: dibaca menurut hurufnya sendiri, tetapi tetap menempel di sisi awal tampilan.</summary>
    public static readonly DependencyProperty OwnProperty = DependencyProperty.RegisterAttached("Own", typeof(bool), typeof(Direction),
        new PropertyMetadata(false, (d, e) => { if (e.NewValue is true && d is FrameworkElement element) element.Own(); }));
    public static bool GetOwn(DependencyObject element) => (bool)element.GetValue(OwnProperty);
    public static void SetOwn(DependencyObject element, bool value) => element.SetValue(OwnProperty, value);

    /// <inheritdoc cref="OwnProperty"/>
    public static T Own<T>(this T element) where T : FrameworkElement
    {
        bool box = element is TextBox;
        var (text, alignment) = box ? (TextBox.TextProperty, TextBox.TextAlignmentProperty) : (TextBlock.TextProperty, TextBlock.TextAlignmentProperty);
        Follow(FrameworkElement.FlowDirectionProperty, content => Of(content));
        if (element.GetValue(alignment) is TextAlignment.Left) Follow(alignment, content => Of(content) == Reading ? TextAlignment.Left : TextAlignment.Right);
        return element;

        void Follow(DependencyProperty property, Func<string?, object> read) =>
            element.SetBinding(property, new Binding { Source = element, Path = new PropertyPath(text), Mode = BindingMode.OneWay, Converter = new ContentConverter(read) });
    }

    private sealed class ContentConverter(Func<string?, object> read) : IValueConverter
    {
        public object Convert(object? value, Type target, object? parameter, System.Globalization.CultureInfo culture) => read(value as string);
        public object ConvertBack(object? value, Type target, object? parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Membalik ikon panah ke samping, karena huruf ikon tidak ikut tercermin.</summary>
    public static void Turn(params FrameworkElement[] arrows)
    {
        if (!L.IsRightToLeft) return;
        foreach (var arrow in arrows) (arrow.RenderTransformOrigin, arrow.RenderTransform) = (new Point(0.5, 0.5), new ScaleTransform(-1, 1));
    }

    public static MessageBoxResult Ask(Window? owner, string text, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.Warning)
    {
        var options = L.IsRightToLeft ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None;
        return owner is null ? MessageBox.Show(text, "Lekuk", buttons, image, MessageBoxResult.None, options) : MessageBox.Show(owner, text, "Lekuk", buttons, image, MessageBoxResult.None, options);
    }
}
