using Lekuk.Core;

namespace Lekuk.Tests;

public class HardwareTests
{
    [Theory]
    [InlineData("NVIDIA GeForce RTX 4050 Laptop GPU", "RTX 4050", true)]
    [InlineData("AMD Radeon 780M Graphics", "Radeon 780M", false)]
    [InlineData("AMD Radeon(TM) Graphics", "Radeon", false)]
    [InlineData("AMD Radeon RX 7800 XT", "Radeon RX 7800 XT", true)]
    [InlineData("Intel(R) UHD Graphics 770", "UHD 770", false)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", "Arc A770", true)]
    public void Gpu_names(string name, string brief, bool discrete)
    {
        Assert.Equal(brief, new GpuState(name, discrete, null, null, null, null).ShortName);
        Assert.Equal(discrete, GpuState.LooksDiscrete(name));
    }

    [Fact]
    public void Temperature_takes_the_hottest_real_sensor()
    {
        Assert.Equal(75, HardwareState.Hottest([3010, 3482, 3182]));
        Assert.Null(HardwareState.Hottest([3010])); // angka tetap dari papan induk tanpa sensor
        Assert.Null(HardwareState.Hottest([0, 2732, 9999]));
        Assert.Null(HardwareState.Hottest([]));
    }

    [Fact]
    public void Missing_values_stay_missing()
    {
        Assert.Null(HardwareState.Empty.FanRpm);
        Assert.Null(HardwareState.Empty.Main);
        var two = new HardwareState(null, null, [new("A", true, 0, null, null, null), new("B", false, 90, 60, 1800, 1)]);
        Assert.Equal(("A", 1800), (two.Main!.Name, two.FanRpm));
        Assert.False(HardwareState.IsHot(null));
        Assert.True(HardwareState.IsHot(95));
    }
}
