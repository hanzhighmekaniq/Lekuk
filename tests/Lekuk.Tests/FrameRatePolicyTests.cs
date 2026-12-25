using Lekuk.Core;

namespace Lekuk.Tests;

public class FrameRatePolicyTests
{
    [Theory]
    [InlineData(null, 144, false, 144)]
    [InlineData(null, 60, false, 60)]
    [InlineData(null, 144, true, 60)]
    [InlineData(null, 48, true, 48)]
    [InlineData(null, 0, false, 60)]
    [InlineData(null, 1, false, 60)]
    [InlineData(30, 144, false, 30)]
    [InlineData(144, 60, false, 60)]
    [InlineData(120, 144, true, 120)]
    public void Resolve(int? requested, int hz, bool saver, int expected) =>
        Assert.Equal(expected, FrameRatePolicy.Resolve(requested, hz, saver));

    [Theory]
    [InlineData(144, 30)]
    [InlineData(144, 60)]
    [InlineData(144, 120)]
    [InlineData(144, 144)]
    [InlineData(165, 60)]
    [InlineData(60, 60)]
    public void DockKeepsFrameBudget(int hz, int fps)
    {
        var pacer = new FramePacer();
        int frames = 0;
        for (int i = 0; i < hz * 10; i++)
        {
            var now = TimeSpan.FromMilliseconds(Math.Round(i * 1000.0 / hz));
            if (pacer.TryAdvance(now, fps, out _)) frames++;
            Assert.False(pacer.TryAdvance(now, fps, out _));
        }
        Assert.Equal(fps * 10, frames);
    }

    [Fact]
    public void DockRecoversWithoutBurst()
    {
        var pacer = new FramePacer();
        Assert.True(pacer.TryAdvance(TimeSpan.Zero, 60, out _));
        Assert.True(pacer.TryAdvance(TimeSpan.FromSeconds(4), 60, out double elapsed));
        Assert.Equal(0.05, elapsed);
        Assert.False(pacer.TryAdvance(TimeSpan.FromMilliseconds(4005), 60, out _));
        Assert.True(pacer.TryAdvance(TimeSpan.FromMilliseconds(4010), 120, out _));
        pacer.Reset();
        Assert.True(pacer.TryAdvance(TimeSpan.FromMilliseconds(4012), 120, out _));
    }
}
