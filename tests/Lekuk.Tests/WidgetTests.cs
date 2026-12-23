using Lekuk.Core;
using Lekuk.Core.Daily;
using Lekuk.Core.Widgets;

namespace Lekuk.Tests;

public sealed class WidgetTests
{
    private const double W = 1536, H = 824, M = 16;

    private static Widget New(double x, double y, WidgetSize size = WidgetSize.Small, string id = "a") => new(id, WidgetKind.Note, size, x, y);

    [Fact]
    public void Neighbours_on_the_grid_are_one_gap_apart()
    {
        var (small, height) = WidgetGrid.Size(WidgetSize.Small);
        Assert.Equal((168, 168), (small, height));
        Assert.Equal((344, 344), WidgetGrid.Size(WidgetSize.Large));
        Assert.Equal(2 * small + WidgetGrid.Gap, WidgetGrid.Size(WidgetSize.Wide).Width);
    }

    [Theory]
    [InlineData(0, 0, 16, 16)] // tidak boleh menembus batas tepi
    [InlineData(70, 60, 60, 60)] // ke titik grid terdekat
    [InlineData(1349, 645, 1352, 640)] // tepi kanan dan bawah juga menjadi tempat merapat
    [InlineData(9999, 9999, 1352, 640)] // dari monitor yang sudah dilepas
    [InlineData(-500, -80, 16, 16)]
    public void Dropped_widgets_snap_and_stay_visible(double x, double y, double toX, double toY) =>
        Assert.Equal((toX, toY), WidgetGrid.Place(x, y, WidgetSize.Small, W, H, M, true));

    [Fact]
    public void Without_snapping_only_the_edges_matter()
    {
        Assert.Equal((71.5, 63), WidgetGrid.Place(71.5, 63, WidgetSize.Small, W, H, M, false));
        Assert.Equal((M, M), WidgetGrid.Place(300, 300, WidgetSize.Large, 320, 320, M, true)); // layar lebih kecil dari widget
    }

    [Fact]
    public void Changing_the_margin_moves_each_widget_with_its_own_edge()
    {
        // Kiri atas, kanan atas, dan yang ditaruh bebas di tengah.
        Widget[] all = [New(M, M, id: "kiri"), New(W - M - 168, M, id: "kanan"), New(701.5, 333, id: "bebas")];
        var moved = WidgetGrid.Shift(all, M, 40, _ => (W, H));
        Assert.Equal([(40, 40), (W - 40 - 168, 40), (701.5, 333)], moved.Select(w => (w.X, w.Y)));
        Assert.Equal(all, WidgetGrid.Shift(moved, 40, M, _ => (W, H))); // dan kembali tepat ke tempat semula

        // Satu kolom penuh tidak muat lagi dengan jarak yang lebih besar; tidak ada yang bertumpuk.
        var column = Enumerable.Range(0, 4).Select(i => New(M, M + i * 176, id: $"{i}")).ToArray();
        var tight = WidgetGrid.Shift(column, M, 60, _ => (W, 4 * 176 + M));
        for (int i = 0; i < 4; i++) for (int j = 0; j < i; j++) Assert.False(tight[i].Bounds().Overlaps(tight[j].Bounds(), 0));
    }

    [Fact]
    public void New_widgets_fill_free_space_from_the_top_right()
    {
        var placed = new List<Widget>();
        foreach (var size in new[] { WidgetSize.Wide, WidgetSize.Small, WidgetSize.Small, WidgetSize.Large, WidgetSize.Tall })
        {
            var (x, y) = WidgetGrid.FindFree(placed, size, W, H, M);
            placed.Add(New(x, y, size, $"{placed.Count}"));
        }
        Assert.Equal((W - M - 344, M), (placed[0].X, placed[0].Y));
        Assert.Equal((W - M - 168, M + 176), (placed[1].X, placed[1].Y));
        for (int i = 0; i < placed.Count; i++)
        {
            var box = placed[i].Bounds();
            Assert.True(box.X >= M && box.Y >= M && box.X + box.Width <= W - M && box.Y + box.Height <= H - M);
            for (int j = 0; j < i; j++) Assert.False(box.Overlaps(placed[j].Bounds(), WidgetGrid.Gap - 0.5));
        }
        Assert.Equal((M, M), WidgetGrid.FindFree([], WidgetSize.Large, 200, 200, M)); // tetap memberi tempat walau tidak muat
    }

    [Fact]
    public void Arranging_keeps_content_and_returns_everything_to_the_main_screen()
    {
        var note = New(9000, 9000) with { Monitor = @"\\.\DISPLAY9", Note = 7, Color = "#FFD666" };
        var result = WidgetGrid.Arrange([note, New(9000, 9000, id: "b")], W, H, M);
        Assert.Equal((7, "#FFD666", ""), (result[0].Note, result[0].Color, result[0].Monitor));
        Assert.NotEqual(result[0].Y, result[1].Y);
    }

    [Fact]
    public void Broken_widget_settings_are_repaired()
    {
        var s = new AppSettings
        {
            WidgetOpacity = 400, WidgetMargin = -3,
            Widgets =
            [
                null!, New(1, 2) with { Color = "pelangi", Cities = null! }, New(3, 4), new("b", WidgetKind.Clock, WidgetSize.Small, 5, 6),
                new("c", WidgetKind.Date, WidgetSize.Small, double.NaN, 0),
            ],
        }.Normalize();
        Assert.Equal((100, 0), (s.WidgetOpacity, s.WidgetMargin));
        Assert.Equal(["a", "b"], s.Widgets.Select(w => w.Id));
        Assert.Equal("", s.Widgets[0].Color);
        Assert.Empty(s.Widgets[0].Cities);
        Assert.Equal(WidgetSize.Wide, s.Widgets[1].Size);
    }

    [Fact]
    public void Every_kind_has_a_default_size()
    {
        foreach (var kind in Enum.GetValues<WidgetKind>()) Assert.NotEmpty(WidgetGrid.Sizes(kind));
    }

    [Fact]
    public void Notes_are_kept_edited_deleted_and_restored()
    {
        using var store = new Store(":memory:");
        var book = new NoteBook(store);
        var t = new DateTime(2026, 12, 24, 9, 0, 0);
        long a = book.Add("\n  Belanja\nsusu", t), b = book.Add("Ide", t.AddMinutes(1));
        Assert.Equal([b, a], book.Items.Select(n => n.Id));
        Assert.Equal("Belanja", book.Find(a)!.Title);
        Assert.False(book.Update(a, "\n  Belanja\nsusu", t.AddMinutes(2)));
        Assert.True(book.Update(a, "Belanja\nroti", t.AddMinutes(2)));
        Assert.Equal(a, book.Items[0].Id);

        var gone = book.Find(a)!;
        book.Delete(a);
        Assert.False(book.Update(a, "hidup lagi", t));
        long c = book.Add("Baru", t.AddMinutes(3));
        Assert.NotEqual(a, c); // nomor lama tidak dipakai ulang oleh catatan lain
        book.Restore(gone);
        Assert.Equal("Belanja\nroti", new NoteBook(store).Find(a)!.Text);
    }

    [Fact]
    public void Battery_history_is_sparse_and_forgets_yesterday()
    {
        using var store = new Store(":memory:");
        var log = new PowerLog(store);
        var t = new DateTime(2026, 12, 24, 9, 0, 0);
        Assert.True(log.Add(80, false, t));
        Assert.False(log.Add(79, false, t.AddMinutes(5)));
        Assert.True(log.Add(79, true, t.AddMinutes(6))); // pengisi daya dipasang
        Assert.True(log.Add(85, true, t.AddMinutes(17)));
        Assert.Equal([80, 79, 85], log.Read(t.AddMinutes(20)).Select(p => p.Percent));
        Assert.False(new PowerLog(store).Add(86, true, t.AddMinutes(20))); // dijalankan ulang tidak menambah titik rapat
        Assert.True(log.Add(40, false, t.AddHours(25)));
        Assert.Equal([40], log.Read(t.AddHours(25)).Select(p => p.Percent));
    }
}
