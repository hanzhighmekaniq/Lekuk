using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using Lekuk.Core;
using Microsoft.Win32;

namespace Lekuk.Windows;

public enum SensorSetup { Done, Failed, NoFans, Refused }

/// <summary>Pembaca putaran kipas (Lekuk.Sensor), layanan kecil terpisah karena firmware laptop hanya terbuka untuk administrator.</summary>
public static class SensorService
{
    private const string Name = "HanzDeckSensor";

    public static bool IsInstalled
    {
        get { using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Name); return key is not null; }
    }

    private static readonly string[] Makers = ["LENOVO", "Acer", "ASUS"];

    /// <summary>Dilihat dari mereknya; model yang tidak punya sensornya baru ketahuan saat dipasang.</summary>
    public static bool IsOffered
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            return IsInstalled || key?.GetValue("SystemManufacturer") is string maker && Makers.Any(m => maker.StartsWith(m, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Windows meminta izin administrator sebelum ini berjalan.</summary>
    public static async Task<SensorSetup> SetAsync(bool on)
    {
        try
        {
            using var run = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, Name + ".exe"), on ? "--pasang" : "--hapus") { UseShellExecute = true, Verb = "runas" });
            if (run is null) return SensorSetup.Failed;
            await run.WaitForExitAsync();
            return run.ExitCode switch { 0 => SensorSetup.Done, 3 => SensorSetup.NoFans, 1223 => SensorSetup.Refused, _ => SensorSetup.Failed };
        }
        catch (Win32Exception ex) { return ex.NativeErrorCode == 1223 ? SensorSetup.Refused : SensorSetup.Failed; }
    }

    /// <summary>Dipanggil dari thread latar. Null bila layanannya tidak ada atau tidak menjawab.</summary>
    public static FanReading? Read(string pipe = Name)
    {
        try
        {
            using var limit = new CancellationTokenSource(700);
            // Anonim: layanannya tidak perlu, dan tidak bisa, bertindak sebagai pengguna.
            using var stream = new NamedPipeClientStream(".", pipe, PipeDirection.In, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            stream.ConnectAsync(limit.Token).GetAwaiter().GetResult();
            var text = new byte[64];
            int length = stream.ReadAtLeastAsync(text, text.Length, false, limit.Token).AsTask().GetAwaiter().GetResult();
            return FanReading.Parse(Encoding.ASCII.GetString(text, 0, length));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException or TimeoutException) { return null; }
    }
}
