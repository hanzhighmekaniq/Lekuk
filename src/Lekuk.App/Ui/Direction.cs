using System.Windows;
using System.Windows.Controls;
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
