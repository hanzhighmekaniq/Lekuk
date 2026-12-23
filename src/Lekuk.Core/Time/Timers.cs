using System.Text.Json.Serialization;

namespace Lekuk.Core.Time;

/// <summary>
/// Hitung mundur berdasarkan waktu selesai, bukan jumlah detak, sehingga tetap tepat setelah laptop tidur
/// atau aplikasi dibuka ulang.
/// </summary>
public sealed class Countdown
{
    public TimeSpan Length { get; set; } = TimeSpan.FromMinutes(5);
    public DateTimeOffset? EndsAt { get; set; }
    /// <summary>Sisa saat dijeda; null berarti belum dimulai.</summary>
    public TimeSpan? Paused { get; set; }

    [JsonIgnore] public bool IsRunning => EndsAt is not null;
    [JsonIgnore] public bool IsActive => IsRunning || Paused is not null;

    public TimeSpan Remaining(DateTimeOffset now)
    {
        var left = EndsAt is { } end ? end - now : Paused ?? Length;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    public void Start(DateTimeOffset now)
    {
        EndsAt ??= now + Remaining(now);
        Paused = null;
    }

    public void Pause(DateTimeOffset now)
    {
        if (!IsRunning) return;
        Paused = Remaining(now);
        EndsAt = null;
    }

    public void Reset() => (EndsAt, Paused) = (null, null);

    public void Add(TimeSpan amount, DateTimeOffset now)
    {
        if (EndsAt is { } end) EndsAt = end + amount > now ? end + amount : now;
        else if (Paused is { } left) Paused = left + amount > TimeSpan.Zero ? left + amount : TimeSpan.Zero;
        else Length = Clamp(Length + amount);
    }

    public static TimeSpan Clamp(TimeSpan t) => t < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : t > TimeSpan.FromHours(24) ? TimeSpan.FromHours(24) : t;

    /// <returns>Benar tepat sekali, saat waktunya habis.</returns>
    public bool Tick(DateTimeOffset now)
    {
        if (EndsAt is not { } end || now < end) return false;
        Reset();
        return true;
    }
}

public sealed class LapWatch
{
    public DateTimeOffset? StartedAt { get; set; }
    public TimeSpan Before { get; set; }
    public TimeSpan[] Laps { get; set; } = [];

    [JsonIgnore] public bool IsRunning => StartedAt is not null;
    [JsonIgnore] public bool IsActive => IsRunning || Before > TimeSpan.Zero;

    public TimeSpan Elapsed(DateTimeOffset now) => Before + (StartedAt is { } start && now > start ? now - start : TimeSpan.Zero);
    public void Start(DateTimeOffset now) => StartedAt ??= now;
    public void Pause(DateTimeOffset now) => (Before, StartedAt) = (Elapsed(now), null);
    public void Reset() => (Before, StartedAt, Laps) = (TimeSpan.Zero, null, []);
    /// <summary>Mencatat waktu total pada putaran ini.</summary>
    public void Lap(DateTimeOffset now) { if (IsActive) Laps = [.. Laps, Elapsed(now)]; }
}

public enum PomodoroPhase { Focus, ShortBreak, LongBreak }

public sealed record PomodoroPlan(int FocusMinutes = 25, int ShortMinutes = 5, int LongMinutes = 15, int LongEvery = 4, bool AutoNext = true)
{
    public TimeSpan Length(PomodoroPhase phase) => TimeSpan.FromMinutes(phase switch
    {
        PomodoroPhase.Focus => FocusMinutes,
        PomodoroPhase.ShortBreak => ShortMinutes,
        _ => LongMinutes,
    });
}

public sealed class Pomodoro
{
    public Countdown Clock { get; set; } = new();
    public PomodoroPhase Phase { get; set; }
    /// <summary>Sesi fokus yang selesai dalam putaran ini.</summary>
    public int FocusDone { get; set; }

    /// <summary>Mengikuti perubahan durasi selama fase belum dimulai.</summary>
    public void Prepare(PomodoroPlan plan) { if (!Clock.IsActive) Clock.Length = plan.Length(Phase); }

    public void Reset(PomodoroPlan plan)
    {
        (Phase, FocusDone) = (PomodoroPhase.Focus, 0);
        Clock.Reset();
        Prepare(plan);
    }

    /// <returns>Fase yang baru saja selesai, atau null.</returns>
    public PomodoroPhase? Tick(PomodoroPlan plan, DateTimeOffset now)
    {
        if (!Clock.Tick(now)) return null;
        var finished = Phase;
        Advance(plan);
        if (plan.AutoNext) Clock.Start(now);
        return finished;
    }

    public void Skip(PomodoroPlan plan, DateTimeOffset now)
    {
        bool running = Clock.IsRunning;
        Clock.Reset();
        Advance(plan);
        if (running) Clock.Start(now);
    }

    private void Advance(PomodoroPlan plan)
    {
        if (Phase == PomodoroPhase.Focus)
        {
            FocusDone++;
            Phase = FocusDone % plan.LongEvery == 0 ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak;
        }
        else
        {
            if (Phase == PomodoroPhase.LongBreak) FocusDone = 0;
            Phase = PomodoroPhase.Focus;
        }
        Clock.Length = plan.Length(Phase);
    }
}

/// <summary>Keadaan semua penghitung waktu, disimpan agar tetap berjalan setelah aplikasi dibuka ulang.</summary>
public sealed class TimerState
{
    public Countdown Timer { get; set; } = new();
    public Pomodoro Pomodoro { get; set; } = new();
    public LapWatch Stopwatch { get; set; } = new();
}

public static class TimeText
{
    /// <summary>Dibulatkan ke atas supaya hitung mundur selesai tepat di 0:00.</summary>
    public static string Countdown(TimeSpan t) => Clock(TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds - 0.001)));
    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
    public static string Precise(TimeSpan t) => $"{Clock(t)}{Culture.NumberFormat.NumberDecimalSeparator}{t.Milliseconds / 100}";
}
