using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lekuk.App.Ui;
using Lekuk.Core.Desk;
using Lekuk.Windows;

namespace Lekuk.App.Pages;

/// <summary>Membaca warna benda lewat kamera. Kamera hanya menyala setelah diminta, dan mati begitu halaman ini ditinggalkan.</summary>
public partial class ColorPage : PageView
{
    private readonly CameraReader _camera;
    private readonly Button _keep, _voice;
    private WriteableBitmap? _image;
    private (double R, double G, double B)? _smooth;
    private (byte R, byte G, byte B) _color;
    private CameraState _state = CameraState.Off;
    private int _pending;
    private bool _kept;
    private string _spoken = "", _candidate = "";
    private DateTime _since;
    private SoundPlayer? _player;

    public ColorPage(AppServices app) : base(app)
    {
        InitializeComponent();
        _camera = new(OnFrame);
        Start.Click += async (_, _) => await StartAsync();
        Privacy.Click += (_, _) => Shell.Open("ms-settings:privacy-webcam");
        _keep = Make.Button("", () => { _kept = !_kept; ShowButtons(); });
        _voice = Make.Button(T("Ucapkan"), () => Say(ColorNames.Find(_color.R, _color.G, _color.B)));
        var off = Make.Button(T("Matikan kamera"), Stop);
        Buttons.Children.Add(_keep);
        Buttons.Children.Add(_voice);
        Buttons.Children.Add(off);
        CodeLine.Children.Add(Make.CopyButton(() => App.Shelf.Copy(Hex)));
        foreach (FrameworkElement button in Buttons.Children) button.Margin = new Thickness(0, 6, 6, 0);
        ShowState();
    }

    private string Hex => $"#{_color.R:X2}{_color.G:X2}{_color.B:X2}";

    public override Size PageSize => _state == CameraState.Running ? new(640, 282) : new(560, 238);

    protected override void OnHidden() => Stop();

    private async Task StartAsync()
    {
        _state = CameraState.Starting;
        ShowState();
        App.HoldNotch(true);
        var state = await _camera.StartAsync();
        if (_state != CameraState.Starting) { await _camera.StopAsync(); return; } // halamannya sudah ditinggalkan
        _state = state;
        if (state != CameraState.Running) App.HoldNotch(false);
        (_kept, _smooth, _spoken) = (false, null, "");
        ShowState();
        RequestResize();
    }

    private async void Stop()
    {
        if (_state is CameraState.Off) return;
        _state = CameraState.Off;
        App.HoldNotch(false);
        ShowState();
        if (IsShown) RequestResize();
        await _camera.StopAsync();
        Picture.ImageSource = _image = null;
    }

    private void ShowState()
    {
        bool running = _state == CameraState.Running;
        Live.Show(running);
        Intro.Show(!running);
        Start.IsEnabled = _state != CameraState.Starting;
        Privacy.Show(_state == CameraState.Denied);
        About.Text = _state switch
        {
            CameraState.Starting => T("Menyalakan kamera."),
            CameraState.NoCamera => T("Tidak ada kamera yang terhubung."),
            CameraState.Denied => T("Windows belum mengizinkan aplikasi desktop memakai kamera."),
            CameraState.Busy => T("Kameranya sedang dipakai aplikasi lain."),
            _ => T("Arahkan benda ke tengah gambar untuk mengetahui nama dan kode warnanya. Gambarnya hanya dibaca di memori, tidak disimpan."),
        };
        ShowButtons();
    }

    private void ShowButtons() => _keep.Content = _kept ? T("Lanjutkan") : T("Bekukan");

    // Datang dari thread kamera; bila tampilan belum sempat memakai gambar sebelumnya, gambar ini dilewati.
    private void OnFrame(CameraFrame frame)
    {
        if (Interlocked.Exchange(ref _pending, 1) == 1) return;
        var average = Average(frame);
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () => { _pending = 0; if (_state == CameraState.Running && !_kept) ShowFrame(frame, average); });
    }

    /// <summary>Menampilkan satu gambar; dipakai juga oleh pemeriksa tampilan dengan gambar buatan.</summary>
    public void ShowSample(CameraFrame frame)
    {
        _state = CameraState.Running;
        ShowState();
        ShowFrame(frame, Average(frame));
        RequestResize();
    }

    private void ShowFrame(CameraFrame frame, (double R, double G, double B) average)
    {
        if (_image is null || _image.PixelWidth != frame.Width || _image.PixelHeight != frame.Height)
            Picture.ImageSource = _image = new(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null);
        _image.WritePixels(new(0, 0, frame.Width, frame.Height), frame.Pixels, frame.Width * 4, 0);

        // Diratakan antar gambar supaya nama dan kodenya tidak berkedip.
        var s = _smooth ?? average;
        s = (s.R + (average.R - s.R) * 0.25, s.G + (average.G - s.G) * 0.25, s.B + (average.B - s.B) * 0.25);
        _smooth = s;
        _color = ((byte)Math.Round(s.R), (byte)Math.Round(s.G), (byte)Math.Round(s.B));
        string name = ColorNames.Find(_color.R, _color.G, _color.B);
        Swatch.Background = new SolidColorBrush(Color.FromRgb(_color.R, _color.G, _color.B));
        if (Shade.Text != T(name)) Shade.Text = T(name);
        Codes.Text = Fixed($"{Hex}   RGB {_color.R}, {_color.G}, {_color.B}");

        if (name != _candidate) (_candidate, _since) = (name, DateTime.Now);
        if (App.Settings.Current.ColorVoice && name != _spoken && DateTime.Now - _since > TimeSpan.FromSeconds(1.2)) Say(name);
    }

    private static (double, double, double) Average(CameraFrame frame)
    {
        int half = Math.Max(2, Math.Min(frame.Width, frame.Height) / 24), cx = frame.Width / 2, cy = frame.Height / 2;
        double r = 0, g = 0, b = 0;
        int count = 0;
        for (int y = cy - half; y < cy + half; y++)
            for (int x = cx - half; x < cx + half; x++, count++)
            {
                int at = (y * frame.Width + x) * 4;
                b += frame.Pixels[at]; g += frame.Pixels[at + 1]; r += frame.Pixels[at + 2];
            }
        return (r / count, g / count, b / count);
    }

    private async void Say(string name)
    {
        _spoken = name;
        try
        {
            var wave = await Speech.SayAsync(T(name), Culture.TwoLetterISOLanguageName);
            _player = new(new MemoryStream(wave));
            _player.Play();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or FileNotFoundException) { } // tidak ada suara atau perangkat keluaran
    }
}
