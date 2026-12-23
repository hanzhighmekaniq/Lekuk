using Lekuk.Core;

namespace Lekuk.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lekuk-tes-").FullName;
    private string FilePath => Path.Combine(_folder, "sub", "pengaturan.json");
    private SettingsStore Store => new(FilePath);

    public void Dispose() => Directory.Delete(_folder, true);

    private void Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
    }

    [Fact]
    public void Missing_file_gives_defaults() => Assert.Equal(34, Store.Load().ClosedHeight);

    [Fact]
    public void Values_survive_restart()
    {
        Assert.True(Store.TrySave(new AppSettings
        {
            Theme = NotchTheme.Light, Style = NotchStyle.Floating, CenterSlot = IdleSlot.Cpu,
            Fps = 120, OpacityPercent = 70, Trigger = NotchTrigger.Click, LastPage = NotchPage.System,
        }));
        var s = Store.Load();
        Assert.Equal((NotchTheme.Light, NotchStyle.Floating, IdleSlot.Cpu), (s.Theme, s.Style, s.CenterSlot));
        Assert.Equal((120, 70, NotchTrigger.Click, NotchPage.System), (s.Fps, s.OpacityPercent, s.Trigger, s.LastPage));
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Theory]
    [InlineData("{ rusak")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{ "Theme": "TidakAda" }""")]
    [InlineData("""{ "ClosedHeight": "tinggi" }""")]
    public void Corrupt_file_falls_back_and_is_kept_aside(string text)
    {
        Write(text);
        Assert.Equal(NotchTheme.Dark, Store.Load().Theme);
        Assert.Equal(text, File.ReadAllText(FilePath + ".rusak"));
    }

    [Fact]
    public void Out_of_range_values_are_corrected()
    {
        Write("""{ "ClosedHeight": 999, "OpacityPercent": 0, "ScalePercent": 117, "Fps": 7, "TopMargin": -5, "Accent": "x" }""");
        var s = Store.Load();
        Assert.Equal((44, 40, 100, 0), (s.ClosedHeight, s.OpacityPercent, s.ScalePercent, s.TopMargin));
        Assert.Null(s.Fps);
        Assert.Equal(AppSettings.AccentChoices[0], s.Accent);
    }

    [Fact]
    public void New_pages_are_added_but_hidden_ones_stay_hidden()
    {
        Write("""{ "Pages": ["System", "Home", "System"], "KnownPages": ["Home", "Ai", "System"], "LastPage": "Ai", "MusicWebUrl": "javascript:1" }""");
        var s = Store.Load();
        Assert.Equal([NotchPage.System, NotchPage.Home], s.Pages.Take(2));
        Assert.Contains(NotchPage.Music, s.Pages);
        Assert.DoesNotContain(NotchPage.Ai, s.Pages);
        Assert.Equal(NotchPage.System, s.LastPage);
        Assert.Equal("", s.MusicWebUrl);
    }

    [Fact]
    public void Failed_save_reports_false()
    {
        Directory.CreateDirectory(FilePath); // nama file sudah dipakai folder
        Assert.False(Store.TrySave(new()));
    }

    [Theory]
    [InlineData(IdleSlot.Empty, "")]
    [InlineData(IdleSlot.Clock, "09.05")]
    [InlineData(IdleSlot.Date, "Rab, 23 Des")]
    [InlineData(IdleSlot.Battery, "80%")]
    [InlineData(IdleSlot.Cpu, "")]
    [InlineData(IdleSlot.Ram, "RAM 41%")]
    public void Idle_text(IdleSlot slot, string expected) =>
        Assert.Equal(expected, IdleText.Format(slot, new DateTime(2026, 12, 23, 9, 5, 0), new(80, null, 41)));
}
