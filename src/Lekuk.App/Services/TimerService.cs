using System.IO;
using Lekuk.Core;
using Lekuk.Core.Time;

namespace Lekuk.App;

public sealed class TimerService
{
    private readonly SettingsService _settings;
    private readonly AlertService _alerts;
    private readonly JsonFile<TimerState> _file;

    public TimerService(SettingsService settings, AlertService alerts, string folder)
    {
        (_settings, _alerts) = (settings, alerts);
        _file = new(Path.Combine(folder, "waktu.json"));
        State = _file.Load();
        State.Pomodoro.Prepare(Plan);
        settings.Changed += () => { State.Pomodoro.Prepare(Plan); Changed?.Invoke(); };
    }

    public TimerState State { get; }
    public event Action? Changed;

    public PomodoroPlan Plan
    {
        get
        {
            var s = _settings.Current;
            return new(s.PomodoroFocus, s.PomodoroShort, s.PomodoroLong, s.PomodoroLongEvery, s.PomodoroAutoNext);
        }
    }

    public void Change(Action<TimerState, DateTimeOffset> change)
    {
        change(State, DateTimeOffset.Now);
        _file.TrySave(State);
        Changed?.Invoke();
    }

    public void Tick()
    {
        var now = DateTimeOffset.Now;
        var length = State.Timer.Length;
        if (State.Timer.Tick(now))
        {
            Finish(new(T("Timer selesai"), T("{0} sudah berlalu.", Minutes(length)), "\uE916")
            {
                Persistent = true,
                Desktop = _settings.Current.PomodoroDesktop,
                Actions = [new(T("Tambah 5 menit"), () => Change((s, t) => { s.Timer.EndsAt = t + TimeSpan.FromMinutes(5); }))],
            });
        }
        if (State.Pomodoro.Tick(Plan, now) is { } finished)
        {
            var next = State.Pomodoro.Phase;
            string body = next switch
            {
                PomodoroPhase.Focus => T("Waktunya fokus {0} menit.", Plan.FocusMinutes),
                PomodoroPhase.ShortBreak => T("Jeda {0} menit.", Plan.ShortMinutes),
                _ => T("Jeda panjang {0} menit.", Plan.LongMinutes),
            };
            Finish(new(finished == PomodoroPhase.Focus ? T("Sesi fokus selesai") : T("Jeda selesai"), body, "\uE916")
            {
                Sound = _settings.Current.PomodoroSound ? null : AlertSound.None,
                Desktop = _settings.Current.PomodoroDesktop,
                Actions = Plan.AutoNext ? [] : [new(T("Mulai"), () => Change((s, t) => s.Pomodoro.Clock.Start(t)))],
            });
        }

        void Finish(Alert alert)
        {
            _file.TrySave(State);
            _alerts.Show(alert with { Pulse = true });
            Changed?.Invoke();
        }
    }

    /// <summary>Yang ditampilkan di bilah tertutup.</summary>
    public string? RunningText(DateTimeOffset now) =>
        State.Timer.IsRunning ? TimeText.Countdown(State.Timer.Remaining(now))
        : State.Pomodoro.Clock.IsRunning ? TimeText.Countdown(State.Pomodoro.Clock.Remaining(now))
        : State.Stopwatch.IsRunning ? TimeText.Clock(State.Stopwatch.Elapsed(now)) : null;

    private static string Minutes(TimeSpan t) => t.TotalHours >= 1 && t.Minutes == 0 ? T("{0} jam", (int)t.TotalHours) : T("{0} menit", (int)Math.Round(t.TotalMinutes));
}
