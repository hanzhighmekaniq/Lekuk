using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lekuk.App;

/// <summary>Pengukuran nyata animasi notch; dijalankan dengan --measure.</summary>
public static class Diagnostics
{
    public static async Task RunAsync(NotchWindow window, string folder)
    {
        int exitCode = 0;
        try
        {
            Directory.CreateDirectory(folder);
            await Task.Delay(1000);
            SavePng(window, Path.Combine(folder, "tertutup.png"));

            var results = new List<object>();
            foreach (int? fps in new int?[] { null, 60, 30 })
            {
                window.RequestedFps = fps;
                results.Add(await MeasureAsync(window, fps));
            }

            window.RequestedFps = null;
            window.Reveal();
            await Task.Delay(700);
            SavePng(window, Path.Combine(folder, "terbuka.png"));
            window.TogglePin();
            await Task.Delay(1000);

            var process = Process.GetCurrentProcess();
            var cpu = process.TotalProcessorTime;
            var clock = Stopwatch.StartNew();
            await Task.Delay(10_000);
            process.Refresh();
            double idle = (process.TotalProcessorTime - cpu) / clock.Elapsed * 100;

            File.WriteAllText(Path.Combine(folder, "hasil.json"), JsonSerializer.Serialize(new
            {
                animasi = results,
                cpuDiamPersenSatuCore = Math.Round(idle, 2),
                memoriMB = process.WorkingSet64 / 1048576,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            exitCode = 1;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "galat.txt"), ex.ToString());
        }
        Application.Current.Shutdown(exitCode);
    }

    // Menghitung perubahan nilai animasi, bukan sekadar panggilan render.
    private static async Task<object> MeasureAsync(NotchWindow window, int? requested)
    {
        var gaps = new List<double>();
        for (int i = 0; i < 12; i++)
        {
            double last = window.Shape.Progress;
            TimeSpan? lastTime = null;
            var clock = Stopwatch.StartNew();
            void OnFrame()
            {
                double value = window.Shape.Progress;
                if (value == last) return;
                last = value;
                if (lastTime is TimeSpan t) gaps.Add((clock.Elapsed - t).TotalMilliseconds);
                lastTime = clock.Elapsed;
            }
            window.Shape.ProgressChanged += OnFrame;
            window.TogglePin();
            await Task.Delay(550);
            window.Shape.ProgressChanged -= OnFrame;
        }
        gaps.Sort();
        return new
        {
            diminta = requested?.ToString() ?? "otomatis",
            target = window.EffectiveFps,
            fpsRataRata = Math.Round(1000 / gaps.Average(), 1),
            jedaP95ms = Math.Round(gaps[(int)(gaps.Count * 0.95)], 1),
            jedaTerburukMs = Math.Round(gaps[^1], 1),
            frame = gaps.Count,
        };
    }

    private static void SavePng(Window window, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        var target = new RenderTargetBitmap(
            (int)(window.ActualWidth * dpi.DpiScaleX), (int)(window.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        target.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
