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

    /// <summary>Arah baca menurut isinya. Angka tanpa huruf dibaca dari kiri; selain itu mengikuti bahasa tampilan.</summary>
    public static FlowDirection Of(string? text) => L.ReadsRightToLeft(text ?? "") switch
    {
        true => FlowDirection.RightToLeft,
        false => FlowDirection.LeftToRight,
        _ => (text ?? "").Any(char.IsAsciiDigit) ? FlowDirection.LeftToRight : Reading,
    };

    /// <summary>Untuk isi milik pengguna, misalnya judul lagu atau catatan: dibaca menurut hurufnya sendiri, tetapi tetap menempel di sisi awal tampilan.</summary>
    public static readonly DependencyProperty OwnProperty = DependencyProperty.RegisterAttached("Own", typeof(bool), typeof(Direction),
        new PropertyMetadata(false, (d, e) => { if (e.NewValue is true && d is FrameworkElement element) element.Own(); }));
    public static bool GetOwn(DependencyObject element) => (bool)element.GetValue(OwnProperty);
    public static void SetOwn(DependencyObject element, bool value) => element.SetValue(OwnProperty, value);

    /// <inheritdoc cref="OwnProperty"/>
    public static T Own<T>(this T element) where T : FrameworkElement
    {
        element.SetValue(StartsProperty, element.GetValue(AlignmentOf(element)) is TextAlignment.Left);
        // Arahnya tidak diikat langsung: WPF membuang ikatan pada FlowDirection saat elemennya dipasang ke jendela yang arahnya berbeda.
        element.SetBinding(ContentProperty, new Binding { Source = element, Path = new PropertyPath(element is TextBox ? TextBox.TextProperty : TextBlock.TextProperty), Mode = BindingMode.OneWay });
        return element;
    }

    private static readonly DependencyProperty ContentProperty = DependencyProperty.RegisterAttached("Content", typeof(string), typeof(Direction), new PropertyMetadata(null, (d, e) => Follow((FrameworkElement)d, (string?)e.NewValue)));
    private static readonly DependencyProperty StartsProperty = DependencyProperty.RegisterAttached("Starts", typeof(bool), typeof(Direction), new PropertyMetadata(false));
    private static readonly DependencyProperty TurnedProperty = DependencyProperty.RegisterAttached("Turned", typeof(bool), typeof(Direction), new PropertyMetadata(false));

    private static DependencyProperty AlignmentOf(FrameworkElement element) => element is TextBox ? TextBox.TextAlignmentProperty : TextBlock.TextAlignmentProperty;

    private static void Follow(FrameworkElement element, string? content)
    {
        var direction = Of(content);
        bool turned = direction != Reading;
        element.FlowDirection = direction;
        if ((bool)element.GetValue(StartsProperty)) element.SetValue(AlignmentOf(element), turned ? TextAlignment.Right : TextAlignment.Left);
        if ((bool)element.GetValue(TurnedProperty) == turned) return;
        element.SetValue(TurnedProperty, turned);
        // Tempat untuk tombol di ujung kolom ketik tetap di sisi yang sama.
        if (element is TextBox { Padding: var p } box && p.Left != p.Right) box.Padding = new Thickness(p.Right, p.Top, p.Left, p.Bottom);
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
        return owner is null ? MessageBox.Show(text, "HanzDeck", buttons, image, MessageBoxResult.None, options) : MessageBox.Show(owner, text, "HanzDeck", buttons, image, MessageBoxResult.None, options);
    }
}
