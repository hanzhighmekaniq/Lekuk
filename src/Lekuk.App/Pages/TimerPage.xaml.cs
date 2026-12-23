using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core;
using Lekuk.Core.Time;

namespace Lekuk.App.Pages;

public partial class TimerPage : PageView
{
    private static readonly int[] Presets = [1, 3, 5, 10, 15, 25, 45, 60];

    private readonly DispatcherTimer _clock = new();
    private TimerKind _kind;
    private string _foot = "";

    private enum TimerKind { Timer, Pomodoro, Stopwatch }

    public TimerPage(AppServices app) : base(app)
    {
        InitializeComponent();
        TimerTab.Checked += (_, _) => Select(TimerKind.Timer);
        PomodoroTab.Checked += (_, _) => Select(TimerKind.Pomodoro);
        StopwatchTab.Checked += (_, _) => Select(TimerKind.Stopwatch);
        Minus.Click += (_, _) => App.Timers.Change((s, t) => s.Timer.Add(TimeSpan.FromMinutes(-1), t));
        Plus.Click += (_, _) => App.Timers.Change((s, t) => s.Timer.Add(TimeSpan.FromMinutes(1), t));
        Toggle.Click += (_, _) => ToggleRun();
        ResetTime.Click += (_, _) => ResetCurrent();
        Extra.Click += (_, _) => App.Timers.Change((s, t) =>
        {
            if (_kind == TimerKind.Pomodoro) s.Pomodoro.Skip(App.Timers.Plan, t);
            else s.Stopwatch.Lap(t);
        });
        _clock.Tick += (_, _) => ShowTime();
        App.Timers.Changed += Refresh;

        var state = App.Timers.State;
        (state.Pomodoro.Clock.IsActive && !state.Timer.IsActive ? PomodoroTab : state.Stopwatch.IsRunning ? StopwatchTab : TimerTab).IsChecked = true;
    }

    public override Size PageSize => new(560, 270);

    protected override void OnShown() => UpdateClock();
    protected override void OnHidden() => _clock.Stop();

    public override void Refresh()
    {
        var state = App.Timers.State;
        bool pomodoro = _kind == TimerKind.Pomodoro, wheel = pomodoro && App.Settings.Current.PomodoroStyle == PomodoroStyle.Wheel;
        Wheel.Show(wheel);
        Blocks.Show(pomodoro && !wheel);
        Digits.FontSize = pomodoro ? 46 : 58;
        Digits.LineHeight = pomodoro ? 50 : 62;
        Digits.Show(!wheel);
        Phase.Show(_kind == TimerKind.Pomodoro);
        Wheel.Margin = new Thickness(0, 0, wheel ? 22 : 0, 0);
        Minus.Show(_kind == TimerKind.Timer);
        Plus.Show(_kind == TimerKind.Timer);
        Extra.Show(_kind != TimerKind.Timer);
        (string icon, string label) = _kind == TimerKind.Pomodoro ? ("\uE893", T("Lewati ke berikutnya")) : ("\uE7C1", T("Catat putaran"));
        Extra.Content = icon;
        Extra.ToolTip = label;
        AutomationProperties.SetName(Extra, label);
        Extra.IsEnabled = _kind == TimerKind.Pomodoro || state.Stopwatch.IsRunning;

        (bool running, bool active) = _kind switch
        {
            TimerKind.Timer => (state.Timer.IsRunning, state.Timer.IsActive),
            TimerKind.Pomodoro => (state.Pomodoro.Clock.IsRunning, state.Pomodoro.Clock.IsActive || state.Pomodoro.FocusDone > 0),
            _ => (state.Stopwatch.IsRunning, state.Stopwatch.IsActive),
        };
        Toggle.Content = running ? T("Jeda") : active ? T("Lanjutkan") : T("Mulai");
        ResetTime.IsEnabled = active;
        BuildFoot();
        UpdateClock();
        ShowTime();
    }

    private void Select(TimerKind kind)
    {
        _kind = kind;
        Refresh();
    }

    private void ToggleRun() => App.Timers.Change((s, t) =>
    {
        switch (_kind)
        {
            case TimerKind.Timer: if (s.Timer.IsRunning) s.Timer.Pause(t); else s.Timer.Start(t); break;
            case TimerKind.Pomodoro: if (s.Pomodoro.Clock.IsRunning) s.Pomodoro.Clock.Pause(t); else s.Pomodoro.Clock.Start(t); break;
            default: if (s.Stopwatch.IsRunning) s.Stopwatch.Pause(t); else s.Stopwatch.Start(t); break;
        }
    });

    private void ResetCurrent() => App.Timers.Change((s, _) =>
    {
        switch (_kind)
        {
            case TimerKind.Timer: s.Timer.Reset(); break;
            case TimerKind.Pomodoro: s.Pomodoro.Reset(App.Timers.Plan); break;
            default: s.Stopwatch.Reset(); break;
        }
    });

    private void UpdateClock()
    {
        var state = App.Timers.State;
        bool run = IsShown && (state.Timer.IsRunning || state.Pomodoro.Clock.IsRunning || state.Stopwatch.IsRunning);
        _clock.Interval = TimeSpan.FromMilliseconds(_kind == TimerKind.Stopwatch ? 50 : 200);
        if (run != _clock.IsEnabled) { if (run) _clock.Start(); else _clock.Stop(); }
    }

    private void ShowTime()
    {
        var state = App.Timers.State;
        var now = DateTimeOffset.Now;
        switch (_kind)
        {
            case TimerKind.Timer:
                Digits.Text = TimeText.Countdown(state.Timer.Remaining(now));
                Caption.Text = state.Timer.EndsAt is { } end ? T("Selesai pukul {0}", L.Clock(end.ToLocalTime().DateTime))
                    : state.Timer.IsActive ? T("Dijeda") : T("Pilih durasi, lalu mulai");
                break;
            case TimerKind.Pomodoro:
                var p = state.Pomodoro;
                var left = p.Clock.Remaining(now);
                Digits.Text = WheelDigits.Text = TimeText.Countdown(left);
                var color = p.Phase == PomodoroPhase.Focus ? Theme.Accent : Theme.Blue;
                double share = p.Clock.IsActive ? left / p.Clock.Length : 1;
                Ring.Set(share, color, Theme.Track);
                Blocks.Set(1 - share, p.Clock.Length.TotalMinutes, color, Theme.Track);
                Phase.Text = p.Phase switch { PomodoroPhase.Focus => T("Fokus"), PomodoroPhase.ShortBreak => T("Jeda pendek"), _ => T("Jeda panjang") };
                Caption.Text = p.Clock.EndsAt is { } until ? T("Sampai pukul {0}", L.Clock(until.ToLocalTime().DateTime))
                    : p.Clock.IsActive ? T("Dijeda") : T("Siap dimulai");
                break;
            default:
                Digits.Text = TimeText.Precise(state.Stopwatch.Elapsed(now));
                Caption.Text = state.Stopwatch.Laps.Length > 0 ? T("{0} putaran", state.Stopwatch.Laps.Length) : state.Stopwatch.IsActive && !state.Stopwatch.IsRunning ? T("Dijeda") : "";
                break;
        }
    }

    private void BuildFoot()
    {
        var state = App.Timers.State;
        var plan = App.Timers.Plan;
        string signature = _kind switch
        {
            TimerKind.Timer => $"t{state.Timer.Length}{state.Timer.IsActive}",
            TimerKind.Pomodoro => $"p{state.Pomodoro.FocusDone}{state.Pomodoro.Phase}{plan}{App.Settings.Current.Accent}",
            _ => $"s{state.Stopwatch.Laps.Length}",
        };
        if (signature == _foot) return;
        _foot = signature;
        Foot.Children.Clear();

        switch (_kind)
        {
            case TimerKind.Timer:
                foreach (int minutes in Presets)
                {
                    var chip = Make.Chip(minutes == 60 ? T("1 jam") : T("{0} mnt", minutes), state.Timer.Length.TotalMinutes == minutes,
                        () => App.Timers.Change((s, _) => s.Timer.Length = TimeSpan.FromMinutes(minutes)));
                    chip.IsEnabled = !state.Timer.IsActive;
                    Foot.Children.Add(chip);
                }
                break;
            case TimerKind.Pomodoro:
                int done = state.Pomodoro.Phase == PomodoroPhase.LongBreak ? plan.LongEvery : state.Pomodoro.FocusDone % plan.LongEvery;
                for (int i = 0; i < plan.LongEvery; i++)
                {
                    var bar = new Border { Width = 34, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(i == 0 ? 8 : 0, 12, 6, 0) };
                    bar.SetResourceReference(Border.BackgroundProperty, i < done ? "Accent" : "Track");
                    Foot.Children.Add(bar);
                }
                Foot.Children.Add(Small(T("{0} dari {1} sesi fokus", done, plan.LongEvery), 6));
                break;
            default:
                var laps = state.Stopwatch.Laps;
                for (int i = laps.Length - 1; i >= 0 && i >= laps.Length - 4; i--)
                    Foot.Children.Add(Small($"{i + 1}.  {TimeText.Precise(laps[i] - (i > 0 ? laps[i - 1] : TimeSpan.Zero))}", i == laps.Length - 1 ? 8 : 18));
                break;
        }

        static TextBlock Small(string text, double left)
        {
            var block = Make.Text(text);
            block.VerticalAlignment = VerticalAlignment.Top;
            block.Margin = new Thickness(left, 7, 0, 0);
            return block;
        }
    }
}
