using Lekuk.Core;

namespace Lekuk.Tests;

public class NotchControllerTests
{
    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private static NotchController OpenedByHover()
    {
        var c = new NotchController();
        c.PointerEntered(Ms(0));
        c.Tick(Ms(100));
        Assert.True(c.IsOpen);
        return c;
    }

    [Fact]
    public void Hover_opens_only_after_delay()
    {
        var c = new NotchController();
        c.PointerEntered(Ms(0));
        c.Tick(Ms(50));
        Assert.False(c.IsOpen);
        c.Tick(Ms(90));
        Assert.True(c.IsOpen);
    }

    [Fact]
    public void Passing_pointer_does_not_open()
    {
        var c = new NotchController();
        c.PointerEntered(Ms(0));
        c.PointerLeft(Ms(40));
        c.Tick(Ms(1000));
        Assert.False(c.IsOpen);
        Assert.Null(c.Due);
    }

    [Fact]
    public void Leaving_closes_after_delay_but_returning_cancels()
    {
        var c = OpenedByHover();
        c.PointerLeft(Ms(200));
        c.PointerEntered(Ms(300));
        c.Tick(Ms(1000));
        Assert.True(c.IsOpen);
        c.PointerLeft(Ms(1000));
        c.Tick(Ms(1280));
        Assert.False(c.IsOpen);
    }

    [Fact]
    public void Pinned_notch_stays_open_until_unpinned()
    {
        var c = OpenedByHover();
        c.TogglePin();
        c.PointerLeft(Ms(200));
        c.Tick(Ms(5000));
        Assert.True(c.IsOpen);
        c.TogglePin();
        Assert.False(c.IsOpen);
    }

    [Fact]
    public void Clicking_the_notch_never_pins_it()
    {
        var c = OpenedByHover();
        c.Clicked(Ms(150));
        c.Clicked(Ms(160));
        Assert.True(c.IsOpen);
        Assert.False(c.IsPinned);
        c.PointerLeft(Ms(200));
        c.Tick(Ms(480));
        Assert.False(c.IsOpen);

        // Klik juga tidak melepas sematan yang memang dipasang.
        c.TogglePin();
        c.Clicked(Ms(600));
        Assert.True(c.IsPinned);
    }

    [Fact]
    public void Clicking_the_closed_notch_opens_it_at_once()
    {
        var c = new NotchController();
        c.PointerEntered(Ms(0));
        c.Clicked(Ms(20));
        Assert.True(c.IsOpen);
        c.PointerLeft(Ms(100));
        c.Tick(Ms(380));
        Assert.False(c.IsOpen);
    }

    [Fact]
    public void Click_mode_ignores_hover_and_toggles_on_click()
    {
        var c = new NotchController { Trigger = NotchTrigger.Click };
        c.PointerEntered(Ms(0));
        c.Tick(Ms(1000));
        Assert.False(c.IsOpen);
        c.Clicked(Ms(1000));
        Assert.True(c.IsOpen);
        c.Clicked(Ms(1100));
        Assert.False(c.IsOpen);
    }

    [Fact]
    public void ForceClose_unpins_and_raises_event_once()
    {
        var c = OpenedByHover();
        c.TogglePin();
        int events = 0;
        c.OpenChanged += _ => events++;
        c.ForceClose();
        c.ForceClose();
        Assert.False(c.IsPinned);
        Assert.Equal(1, events);
    }

    [Fact]
    public void Peek_closes_by_itself_unless_pointer_enters()
    {
        var c = new NotchController();
        c.Peek(Ms(0), Ms(4000));
        c.Tick(Ms(3999));
        Assert.True(c.IsOpen);
        c.Tick(Ms(4000));
        Assert.False(c.IsOpen);

        c.Peek(Ms(5000), Ms(4000));
        c.PointerEntered(Ms(6000));
        c.Tick(Ms(20000));
        Assert.True(c.IsOpen);
    }

    [Fact]
    public void Held_notch_waits_until_released()
    {
        var c = OpenedByHover();
        c.SetHeld(true, Ms(150));
        c.PointerLeft(Ms(200));
        c.Tick(Ms(9000));
        Assert.True(c.IsOpen);
        c.SetHeld(false, Ms(9000));
        c.Tick(Ms(9280));
        Assert.False(c.IsOpen);
    }
}
