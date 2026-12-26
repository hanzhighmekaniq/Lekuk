using Lekuk.Core;

namespace Lekuk.Tests;

public class ReorderTests
{
    private static readonly double[] Rows = [40, 40, 80, 40];

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 20, 0)]
    [InlineData(0, 21, 1)]
    [InlineData(0, 80, 1)]
    [InlineData(0, 81, 2)]
    [InlineData(0, 999, 3)]
    [InlineData(3, -40, 3)]
    [InlineData(3, -41, 2)]
    [InlineData(3, -999, 0)]
    [InlineData(1, -21, 0)]
    public void Baris_lain_dilewati_setelah_tengahnya(int from, double shift, int expected) => Assert.Equal(expected, Reorder.Slot(Rows, from, shift));

    [Theory]
    [InlineData(0, 2, 120)]
    [InlineData(2, 0, -80)]
    [InlineData(1, 1, 0)]
    public void Jarak_ke_tempat_baru_sebesar_baris_yang_dilewati(int from, int to, double expected) => Assert.Equal(expected, Reorder.Travel(Rows, from, to));

    [Theory]
    [InlineData(0, 2, "bcad")]
    [InlineData(3, 0, "dabc")]
    [InlineData(1, 9, "acdb")]
    public void Yang_lain_tetap_berurutan(int from, int to, string expected)
    {
        var list = "abcd".ToList();
        Reorder.Move(list, from, to);
        Assert.Equal(expected, string.Concat(list));
    }
}
