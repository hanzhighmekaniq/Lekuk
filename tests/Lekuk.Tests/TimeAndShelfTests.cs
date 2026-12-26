using System.Text.Json;
using Lekuk.Core;
using Lekuk.Core.Shelf;
using Lekuk.Core.Time;

namespace Lekuk.Tests;

public sealed class TimeAndShelfTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lekuk-rak-").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static readonly DateTimeOffset T0 = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void Countdown_survives_sleep_and_fires_once()
    {
        var c = new Countdown { Length = Min(10) };
        c.Start(T0);
        Assert.False(c.Tick(T0 + Min(9.9)));
        Assert.True(c.Tick(T0 + Min(500))); // laptop tidur berjam-jam
        Assert.False(c.Tick(T0 + Min(501)));
        Assert.Equal(Min(10), c.Remaining(T0 + Min(501)));
    }

    [Fact]
    public void Countdown_pause_resume_and_add()
    {
        var c = new Countdown { Length = Min(10) };
        c.Start(T0);
        c.Pause(T0 + Min(4));
        Assert.Equal(Min(6), c.Remaining(T0 + Min(60)));
        c.Start(T0 + Min(60));
        c.Add(Min(5), T0 + Min(60));
        Assert.Equal(Min(11), c.Remaining(T0 + Min(60)));
        c.Add(Min(-99), T0 + Min(60));
        Assert.True(c.Tick(T0 + Min(60)));
        c.Add(Min(-99), T0);
        Assert.Equal(Min(1), c.Length);
    }

    [Fact]
    public void Timers_continue_after_restart()
    {
        var s = new TimerState();
        s.Timer.Start(T0);
        s.Stopwatch.Start(T0);
        s.Stopwatch.Lap(T0 + Min(1));
        var back = JsonSerializer.Deserialize<TimerState>(JsonSerializer.Serialize(s))!;
        Assert.Equal(Min(3), back.Timer.Remaining(T0 + Min(2)));
        Assert.Equal(Min(2), back.Stopwatch.Elapsed(T0 + Min(2)));
        Assert.Equal([Min(1)], back.Stopwatch.Laps);
    }

    [Fact]
    public void Pomodoro_takes_long_break_after_four_focus_sessions()
    {
        var plan = new PomodoroPlan();
        var p = new Pomodoro();
        p.Prepare(plan);
        p.Clock.Start(T0);
        var phases = new List<PomodoroPhase>();
        var now = T0;
        for (int i = 0; i < 9; i++)
        {
            now += p.Clock.Remaining(now);
            phases.Add(p.Tick(plan, now)!.Value);
        }
        Assert.Equal("F S F S F S F L F", string.Join(' ', phases.Select(x => x.ToString()[0])));
        Assert.Equal(1, p.FocusDone);
    }

    [Fact]
    public void Pomodoro_without_auto_next_waits()
    {
        var plan = new PomodoroPlan(AutoNext: false);
        var p = new Pomodoro();
        p.Prepare(plan);
        p.Clock.Start(T0);
        Assert.Equal(PomodoroPhase.Focus, p.Tick(plan, T0 + Min(25)));
        Assert.False(p.Clock.IsRunning);
        Assert.Equal(Min(5), p.Clock.Remaining(T0 + Min(99)));
        p.Prepare(plan with { ShortMinutes = 7 });
        Assert.Equal(Min(7), p.Clock.Length);
    }

    [Theory]
    [InlineData(59.2, "01:00")]
    [InlineData(59, "00:59")]
    [InlineData(0, "00:00")]
    [InlineData(3661, "1:01:01")]
    public void Countdown_text_rounds_up(double seconds, string text) => Assert.Equal(text, TimeText.Countdown(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Clipboard_dedupes_limits_and_keeps_pins()
    {
        var h = new ClipboardHistory { Limit = 5 };
        h.Add("satu", T0);
        h.TogglePin(h.Items[0].Id);
        for (int i = 0; i < 10; i++) h.Add($"teks {i}", T0);
        h.Add("teks 7", T0);
        h.Add("   ", T0);
        h.Add(new string('x', ClipboardHistory.MaxLength + 1), T0);
        Assert.Equal(["teks 7", "teks 9", "teks 8", "teks 6", "satu"], h.Items.Select(i => i.Text));
        Assert.Equal("satu", h.Find("SAT").Single().Text);
        h.Clear();
        Assert.Equal("satu", Assert.Single(h.Items).Text);
    }

    [Fact]
    public void Clipboard_images_are_deduped_and_capped_by_size()
    {
        static ClipImage Image(string hash, int megabytes) => new(new byte[megabytes * 1_000_000], [], 100, 50, hash);
        var h = new ClipboardHistory();
        h.Add(Image("a", 10), T0);
        h.TogglePin(h.Items[0].Id);
        h.Add("teks", T0);
        foreach (string hash in new[] { "b", "c", "d" }) h.Add(Image(hash, 15), T0);
        h.Add(Image("terlalu besar", 60), T0);
        Assert.Equal(["d", "c", "teks", "a"], h.Items.Select(i => i.Key)); // "b" dibuang, yang disematkan dan teks tetap
        h.Add(Image("c", 15), T0);
        Assert.Equal(["c", "d", "teks", "a"], h.Items.Select(i => i.Key));
        Assert.Equal("teks", h.Find("teks").Single().Text); // gambar tidak ikut pencarian teks
        Assert.Equal(4, h.Find("").Count());
    }

    [Fact]
    public void Shelf_keeps_references_without_touching_files()
    {
        string file = Path.Combine(_folder, "Laporan akhir.txt");
        File.WriteAllText(file, "isi");
        var shelf = new FileShelf();
        Assert.Equal(2, shelf.Add([$"\"{file}\"", file.ToUpperInvariant(), _folder + "\\", "relatif.txt", Path.Combine(_folder, "tidak ada")]));
        shelf.Remove(file);
        Assert.Equal([_folder], shelf.Paths);
        Assert.True(File.Exists(file));

        Assert.Equal(file, FileShelf.Resolve($" \"{file}\" "));
        Assert.Equal(file, FileShelf.Resolve(new Uri(file).AbsoluteUri));
        Assert.Equal(Path.GetTempPath().TrimEnd('\\'), FileShelf.Resolve("%TEMP%")?.TrimEnd('\\'), true);
        Assert.All(["", "relatif.txt", "https://contoh.id/a.txt", Path.Combine(_folder, "tidak ada")], bad => Assert.Null(FileShelf.Resolve(bad)));
    }

    [Theory]
    [InlineData(AlertSound.Bell)]
    [InlineData(AlertSound.Soft)]
    [InlineData(AlertSound.Rise)]
    public void Tones_are_audible_wav_without_clipping(AlertSound sound)
    {
        short Peak(int volume)
        {
            var wav = Tones.Create(sound, volume);
            Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
            return Enumerable.Range(0, (wav.Length - 44) / 2).Max(i => Math.Abs(Math.Max(BitConverter.ToInt16(wav, 44 + i * 2), (short)-32767)));
        }
        Assert.InRange(Peak(100), 8000, 32000);
        Assert.True(Peak(40) < Peak(100) / 2);
        Assert.Equal(0, Peak(0));
    }
}
