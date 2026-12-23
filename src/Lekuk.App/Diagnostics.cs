using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lekuk.Core;

namespace Lekuk.App;

/// <summary>Pengukuran nyata animasi notch; dijalankan dengan --measure atau --snapshot.</summary>
public static class Diagnostics
{
    public static async Task RunAsync(NotchWindow window, SettingsService settings, string folder, string mode)
    {
        int exitCode = 0;
        try
        {
            Directory.CreateDirectory(folder);
            await Task.Delay(1200);
            if (mode == "--snapshot")
            {
                SavePng(window, Path.Combine(folder, "tertutup.png"));
                window.Reveal();
                await Task.Delay(700);
                SavePng(window, Path.Combine(folder, "beranda.png"));
                window.SelectPage(NotchPage.System);
                await Task.Delay(1300);
                SavePng(window, Path.Combine(folder, "sistem.png"));
                var panel = new SettingsWindow(settings) { ShowActivated = false };
                panel.Show();
                await Task.Delay(600);
                SavePng(panel, Path.Combine(folder, "pengaturan.png"));
                panel.Close();
                Application.Current.Shutdown();
                return;
            }

            var results = new List<object>();
            foreach (int? fps in mode == "--fps" ? new int?[] { null } : [null, 60, 30])
            {
                settings.Update(s => s.Fps = fps);
                results.Add(await MeasureAsync(window, fps));
            }
            if (mode == "--fps")
            {
                File.WriteAllText(Path.Combine(folder, "hasil.json"), JsonSerializer.Serialize(results));
                Application.Current.Shutdown();
                return;
            }
            settings.Update(s => s.Fps = null);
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
        var worstPerCycle = new List<double>();
        for (int i = 0; i < 12; i++)
        {
            int start = gaps.Count;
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
            worstPerCycle.Add(Math.Round(gaps.Skip(start).DefaultIfEmpty().Max()));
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
            terburukTiapGerakanMs = worstPerCycle,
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
