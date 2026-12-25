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

    [Theory]
    [InlineData("4200 4500 74\n", 4200, 4500, 74)]
    [InlineData("0 0 0\n", 0, 0, null)]
    public void Fan_reading(string text, int first, int second, int? temperature)
    {
        var read = FanReading.Parse(text)!;
        Assert.Equal([first, second], read.Fans);
        Assert.Equal(temperature, read.Temperature);
    }

    [Fact]
    public void Fan_reading_of_a_laptop_with_one_or_three_fans()
    {
        Assert.Equal([3100], FanReading.Parse("3100 55\n")!.Fans);
        Assert.Equal([3100, 3200, 2800], FanReading.Parse("3100 3200 2800 0\n")!.Fans);
    }

    [Theory]
    [InlineData("")]
    [InlineData("4200")]
    [InlineData("1 2 3 4 5 60")]
    [InlineData("4200 4500")]
    [InlineData("4200 -1 74")]
    [InlineData("65535 4500 74")]
    [InlineData("halo 4500 74")]
    public void Fan_reading_that_makes_no_sense(string text) => Assert.Null(FanReading.Parse(text));

    [Fact]
    public void Fans_of_the_laptop_come_before_the_gpu_fan()
    {
        var state = new HardwareState(null, null, [new("A", true, 0, null, 1800, null)]);
        Assert.Equal(1800, state.FanRpm);
        Assert.Equal(4500, (state with { Fans = [4200, 4500] }).FanRpm);
        Assert.Equal(0, (state with { Fans = [0, 0] }).FanRpm);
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
