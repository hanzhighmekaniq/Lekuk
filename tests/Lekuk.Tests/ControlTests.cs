using System.Globalization;
using Lekuk.Core;
using Lekuk.Core.Control;
using Lekuk.Core.Search;

namespace Lekuk.Tests;

public sealed class ControlTests
{
    [Theory]
    [InlineData("Ctrl+Alt+N", KeyModifiers.Ctrl | KeyModifiers.Alt, 0x4E)]
    [InlineData("alt + space", KeyModifiers.Alt, 0x20)]
    [InlineData("Shift+Ctrl+3", KeyModifiers.Ctrl | KeyModifiers.Shift, 0x33)]
    [InlineData("F9", KeyModifiers.None, 0x78)]
    [InlineData("Win+Shift+/", KeyModifiers.Win | KeyModifiers.Shift, 0xBF)]
    public void Key_combo_is_read_and_written_the_same(string text, KeyModifiers modifiers, int key)
    {
        var combo = KeyCombo.Parse(text)!.Value;
        Assert.Equal(new KeyCombo(modifiers, key), combo);
        Assert.Equal(combo, KeyCombo.Parse(combo.ToString()));
        Assert.True(combo.IsUsable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Ngawur")]
    [InlineData("A+B")]
    [InlineData(null)]
    public void Broken_key_combo_is_rejected(string? text) => Assert.Null(KeyCombo.Parse(text));

    [Fact]
    public void Typing_keys_alone_cannot_become_global_shortcut()
    {
        Assert.False(KeyCombo.Parse("Shift+A")!.Value.IsUsable);
        Assert.False(KeyCombo.Parse("Space")!.Value.IsUsable);
        Assert.True(KeyCombo.Parse("PrintScreen")!.Value.IsUsable);
        Assert.Null(new Hotkey(HotkeyAction.Search, "Shift+A").Combo);
        Assert.Null(new Hotkey(HotkeyAction.Search, "Alt+Space", false).Combo);
    }

    [Fact]
    public void Settings_keep_one_entry_per_hotkey_and_known_modules()
    {
        var s = new AppSettings
        {
            Hotkeys = [new(HotkeyAction.Search, "ctrl+k"), null!, new(HotkeyAction.Search, "Ctrl+Shift+F", false), new(HotkeyAction.Capture, "ngawur")],
            ControlModules = [ControlModule.Sound, ControlModule.Sound, ControlModule.Wifi],
            KnownModules = [.. Enum.GetValues<ControlModule>().Except([ControlModule.Cast])],
        }.Normalize();
        Assert.Equal(Enum.GetValues<HotkeyAction>(), s.Hotkeys.Select(h => h.Action));
        Assert.Equal(new Hotkey(HotkeyAction.Search, "Ctrl+Shift+F", false), s.Hotkeys.Single(h => h.Action == HotkeyAction.Search));
        Assert.Equal("", s.Hotkeys.Single(h => h.Action == HotkeyAction.Capture).Keys);
        Assert.Equal("Ctrl+Alt+N", s.Hotkeys.Single(h => h.Action == HotkeyAction.PinNotch).Keys);
        Assert.Equal([ControlModule.Sound, ControlModule.Wifi, ControlModule.Cast], s.ControlModules);
    }

    [Fact]
    public void Low_battery_warns_once_per_threshold_until_charged()
    {
        var watch = new BatteryWatch();
        bool[] seen = [.. new (int?, bool)[] { (60, false), (20, false), (19, false), (12, false), (10, false), (9, false), (9, true), (21, false), (20, false), (null, false) }.Select(x => watch.ShouldWarn(x.Item1, x.Item2))];
        Assert.Equal([false, true, false, false, true, false, false, false, true, false], seen);
        Assert.True(new BatteryWatch().ShouldWarn(8, false));
    }

    [Theory]
    [InlineData("12.500 x 4", "50.000")]
    [InlineData("2,5 * 3", "7,5")]
    [InlineData("1.234,56 + 1", "1.235,56")]
    [InlineData("15% dari 80rb", "12.000")]
    [InlineData("200rb - 10%", "180.000")]
    [InlineData("(3 + 4) * -2", "-14")]
    [InlineData("2^10", "1.024")]
    [InlineData("-2^2", "-4")]
    [InlineData("10/4", "2,5")]
    [InlineData("1,5jt : 3", "500.000")]
    [InlineData("100 + 10% + 5", "115")]
    [InlineData("1/3", "0,33333333")]
    public void Calculator_follows_indonesian_numbers(string text, string expected) =>
        Assert.Equal(expected, Calculator.Format(Calculator.Evaluate(text, CultureInfo.GetCultureInfo("id-ID"))!.Value, CultureInfo.GetCultureInfo("id-ID")));

    [Theory]
    [InlineData("1,500 x 2", "3,000")]
    [InlineData("1.5 x 2", "3")]
    public void Calculator_follows_english_numbers(string text, string expected) =>
        Assert.Equal(expected, Calculator.Format(Calculator.Evaluate(text, CultureInfo.GetCultureInfo("en-US"))!.Value, CultureInfo.GetCultureInfo("en-US")));

    [Theory]
    [InlineData("2026")]
    [InlineData("notepad")]
    [InlineData("10/0")]
    [InlineData("3 +")]
    [InlineData("7zip x64")]
    [InlineData("9^999")]
    [InlineData("((((1+2)")]
    public void Ordinary_text_is_not_a_calculation(string text) => Assert.Null(Calculator.Evaluate(text, CultureInfo.GetCultureInfo("id-ID")));

    [Fact]
    public void Deep_nesting_does_not_crash() => Assert.Null(Calculator.Evaluate(new string('(', 5000) + "1", CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("vs")]
    [InlineData("vis cod")]
    [InlineData("code")]
    [InlineData("visual studio code")]
    public void Search_prefers_the_app_the_user_means(string query)
    {
        string[] apps = ["Kalkulator", "Visual Studio Code", "Microsoft Edge", "Decoder", "Discord"];
        Assert.Equal("Visual Studio Code", apps.OrderByDescending(a => SearchRank.Score(a, query)).First());
    }

    [Fact]
    public void Search_ignores_accents_and_unrelated_names()
    {
        Assert.True(SearchRank.Score("Café Menu", "cafe") > SearchRank.Score("My Cafe", "cafe"));
        Assert.Equal(0, SearchRank.Score("Microsoft Edge", "photoshop"));
        Assert.Equal(0, SearchRank.Score("Edge", ""));
        Assert.True(SearchRank.Score("PowerPoint", "pwrp") > 0);
    }
}
