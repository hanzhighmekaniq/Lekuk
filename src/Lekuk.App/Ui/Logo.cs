using System.Windows;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Logo HanzDeck: huruf H dari tujuh ubin aplikasi, dengan baris tengah seperti dock. Ikon programnya digambar di installer/ikon.cs.</summary>
public static class Logo
{
    /// <summary>Kolom dan baris tiap ubin.</summary>
    public static readonly (int Column, int Row)[] Tiles = [(0, 0), (0, 1), (0, 2), (1, 1), (2, 0), (2, 1), (2, 2)];

    public static Geometry Shape { get; } = Draw();

    private static GeometryGroup Draw()
    {
        var shape = new GeometryGroup();
        foreach (var (column, row) in Tiles) shape.Children.Add(new RectangleGeometry(new Rect(column * 7, row * 7, 6, 6), 1.5, 1.5));
        shape.Freeze();
        return shape;
    }
}
