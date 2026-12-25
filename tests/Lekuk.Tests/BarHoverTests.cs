using Lekuk.Core.Docking;

namespace Lekuk.Tests;

public class BarHoverTests
{
    [Fact]
    public void Top_edge_reveals_bar_and_a_small_gap_does_not_close_it()
    {
        var bar = new BarHover();
        Assert.False(bar.Update(0, 12, 30, false));
        Assert.True(bar.Update(10, 1, 30, false));
        Assert.True(bar.Update(500, 34, 30, false));
        Assert.True(bar.Update(670, 42, 30, false));
        Assert.True(bar.Update(710, 30, 30, false));
        Assert.False(bar.Update(1000, 55, 30, false));
        Assert.False(bar.Update(1100, 10, 30, false));
    }

    [Fact]
    public void Menu_holds_the_bar_until_after_dismissal()
    {
        var bar = new BarHover();
        Assert.True(bar.Update(100, -1, 28, true));
        Assert.True(bar.Update(1200, 200, 28, true));
        Assert.True(bar.Update(1400, -1, 28, false));
        Assert.False(bar.Update(1500, -1, 28, false));
    }
}
