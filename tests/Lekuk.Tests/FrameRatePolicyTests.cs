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
}
