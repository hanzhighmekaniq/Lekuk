using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Desk;
using Lekuk.Core.Time;
using Microsoft.Win32;

namespace Lekuk.App.Pages;

public partial class PrompterPage : PageView
{
    /// <summary>Bagian tinggi layar tempat baris yang dibaca berada.</summary>
    private const double ReadingLine = 0.16;

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private double _offset, _end, _perSecond;
    private int _count;
    private bool _running, _stale = true;

    public PrompterPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Play.Click += (_, _) => Toggle();
        Restart.Click += (_, _) => { Stop(); MoveTo(0); };
        Slower.Click += (_, _) => App.Settings.Update(s => s.PrompterSpeed -= 10);
        Faster.Click += (_, _) => App.Settings.Update(s => s.PrompterSpeed += 10);
        Smaller.Click += (_, _) => App.Settings.Update(s => s.PrompterFont -= 2);
        Larger.Click += (_, _) => App.Settings.Update(s => s.PrompterFont += 2);
        Edit.Click += (_, _) => { Stop(); App.Prompter.Edit(); };
        Write.Click += (_, _) => App.Prompter.Edit();
        Paste.Click += (_, _) => Tell(App.Prompter.Paste());
        OpenFile.Click += (_, _) => Pick();
        Remove.Click += (_, _) =>
        {
            string text = App.Prompter.Text;
            Stop();
            App.Prompter.Clear();
            Undo.Show(T("Naskah dilepas"), () => App.Prompter.Set(text));
        };
        Viewport.SizeChanged += (_, e) =>
        {
            // Diukur dari layarnya, bukan dari naskah yang jauh lebih panjang.
            Viewport.OpacityMask = new LinearGradientBrush(
                [new(Colors.Transparent, 0), new(Colors.Black, 0.09), new(Colors.Black, 0.6), new(Color.FromArgb(20, 0, 0, 0), 1)], new(0, 0), new(0, e.NewSize.Height)) { MappingMode = BrushMappingMode.Absolute };
            Measure();
        };
        Viewport.MouseLeftButtonUp += (_, e) => { e.Handled = true; Toggle(); };
        Viewport.MouseWheel += (_, e) => { e.Handled = true; bool again = _running; Stop(); MoveTo(_offset - e.Delta * 0.6); if (again) Run(); };
        _clock.Tick += (_, _) => ShowLeft();
        App.Prompter.Changed += () => { _stale = true; if (IsShown) { Stop(); Refresh(); RequestResize(); } };
        App.Prompter.ToggleRequested += () => { if (IsShown) Toggle(); };
        App.Settings.Changed += () => { if (IsShown) Apply(); };
    }

    private bool HasScript => App.Prompter.Text.Length > 0;

    public override Size PageSize => HasScript ? new(700, 322) : new(620, 236);

    protected override void OnShown() { _stale = true; }

    protected override void OnHidden() => Stop();

    public override void Refresh()
    {
        if (!_stale) return;
        _stale = false;
        var s = App.Settings.Current;
        Stage.Show(HasScript);
        Empty.Show(!HasScript);
        Heading.Text = s.PrompterTitle.Length > 0 ? s.PrompterTitle : T("Prompter");
        Hint.Text = s.PrompterHint.Length > 0 ? s.PrompterHint : T("Naskah berjalan tepat di bawah kamera, jadi mata tetap menatap lawan bicara.");
        if (HasScript) Problem.Text = "";
        if (Script.Text != App.Prompter.Text) { Script.Text = App.Prompter.Text; MoveTo(0); }
        Apply();
    }

    private void Apply()
    {
        var s = App.Settings.Current;
        Speed.Text = T("{0} kata/mnt", s.PrompterSpeed);
        double before = _end > 0 ? _offset / _end : 0;
        bool resized = Script.FontSize != s.PrompterFont, again = _running;
        double speed = _perSecond;
        if (again) Hold();
        Script.FontSize = s.PrompterFont;
        Script.LineHeight = Math.Round(s.PrompterFont * 1.4);
        Measure();
        if (resized) MoveTo(before * _end); // tetap di kalimat yang sama setelah hurufnya diubah
        if (again && _count == 0) Run(); else ShowButtons();
        if (speed != _perSecond) ShowLeft();
    }

    private void Measure()
    {
        Script.Width = Math.Max(100, Viewport.ActualWidth);
        Script.Measure(new Size(Script.Width, double.PositiveInfinity));
        double height = Script.DesiredSize.Height;
        System.Windows.Controls.Canvas.SetTop(Script, Math.Round(Viewport.ActualHeight * ReadingLine));
        _end = Math.Max(1, height - Script.LineHeight);
        _perSecond = _end / Math.Max(1, ScriptReader.Length(Script.Text, App.Settings.Current.PrompterSpeed).TotalSeconds);
        ShowLeft();
    }

    private async void Toggle()
    {
        if (!HasScript) return;
        if (_running || _count > 0) { Stop(); return; }
        if (_offset >= _end - 1) MoveTo(0);
        Hold(true);
        if (App.Settings.Current.PrompterCountdown && _offset < 1)
        {
            for (_count = 3; _count > 0; _count--)
            {
                Count.Text = $"{_count}";
                Script.Opacity = 0.25;
                ShowButtons();
                int now = _count;
                await Task.Delay(1000);
                if (_count != now) return; // dibatalkan
            }
            Count.Text = "";
            Script.Opacity = 1;
        }
        Run();
    }

    private void Run()
    {
        double left = _end - _offset;
        if (left <= 0) { Stop(); return; }
        _running = App.Prompter.IsRunning = true;
        var move = new DoubleAnimation(-_offset, -_end, TimeSpan.FromSeconds(left / _perSecond));
        Timeline.SetDesiredFrameRate(move, App.AnimationFps());
        move.Completed += (_, _) => { if (_running && -Shift.Y >= _end - 0.5) Stop(); };
        Shift.BeginAnimation(TranslateTransform.YProperty, move);
        _clock.Start();
        Hold(true);
        ShowButtons();
    }

    /// <summary>Membekukan gerakan di tempatnya sekarang.</summary>
    private void Hold()
    {
        double at = -Shift.Y;
        _running = false;
        MoveTo(at);
    }

    private void Stop()
    {
        _count = 0;
        Count.Text = "";
        Script.Opacity = 1;
        if (_running) Hold();
        App.Prompter.IsRunning = false;
        _clock.Stop();
        Hold(false);
        ShowButtons();
        ShowLeft();
    }

    // Selama berjalan, notch tidak menutup walau mouse menjauh.
    private void Hold(bool held) => App.HoldNotch(held);

    private void MoveTo(double offset)
    {
        _offset = Math.Clamp(offset, 0, _end);
        Shift.BeginAnimation(TranslateTransform.YProperty, null);
        Shift.Y = -_offset;
        ShowLeft();
    }

    private void ShowButtons()
    {
        Play.Content = _running || _count > 0 ? T("Jeda") : _offset > 1 && _offset < _end - 1 ? T("Lanjutkan") : T("Mulai");
        // Saat dibaca, tombolnya meredup supaya tidak mengalihkan mata.
        Controls.Opacity = _running && !Controls.IsMouseOver ? 0.45 : 1;
    }

    private void ShowLeft()
    {
        double at = _running ? -Shift.Y : _offset;
        Left.Text = _perSecond > 0 ? T("sisa {0}", TimeText.Clock(TimeSpan.FromSeconds(Math.Max(0, _end - at) / _perSecond))) : "";
        Controls.Opacity = _running && !Controls.IsMouseOver ? 0.45 : 1;
    }

    private void Pick()
    {
        var dialog = new OpenFileDialog { Title = T("Pilih naskah"), Filter = T("Naskah") + "|" + string.Join(';', ScriptReader.Types.Select(t => "*" + t)) + "|" + T("Semua berkas") + "|*.*" };
        if (dialog.ShowDialog() == true) Tell(App.Prompter.Load(dialog.FileName));
    }

    private void Tell(string? problem) => Problem.Text = problem ?? "";
}
