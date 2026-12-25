using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

namespace Lekuk.Sensor;

/// <summary>Memasang dan menghapus layanannya. Hanya dijalankan sebagai administrator.</summary>
public static class Setup
{
    private const string Title = "HanzDeck Sensor", Listing = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HanzDeckSensor";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    public static string Self => Assembly.GetExecutingAssembly().Location;
    // Di Program Files hanya administrator yang bisa menggantinya, jadi program lain tidak bisa menumpang hak layanan ini.
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Title);
    private static string Installed => Path.Combine(Folder, SensorHost.Name + ".exe");

    public static int Install()
    {
        try { new Fans().Read(); }
        catch (Exception) { return Program.NoFans; }

        Stop();
        Directory.CreateDirectory(Folder);
        if (!IsInstalledCopy) File.Copy(Self, Installed, true);
        if (!Exists) Control($"create {SensorHost.Name} binPath= \"\\\"{Installed}\\\"\" start= auto DisplayName= \"{Title}\"");
        Control($"description {SensorHost.Name} \"Membaca putaran kipas dan suhu laptop untuk HanzDeck. Tidak mengatur apa pun.\"");
        using (var entry = Registry.LocalMachine.CreateSubKey(Listing))
        {
            entry.SetValue("DisplayName", Title);
            entry.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            entry.SetValue("Publisher", "HanzDeck");
            entry.SetValue("DisplayIcon", Installed);
            entry.SetValue("UninstallString", $"\"{Installed}\" {Program.RemoveMode}");
            entry.SetValue("NoModify", 1);
            entry.SetValue("NoRepair", 1);
        }
        using var service = new ServiceController(SensorHost.Name);
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, Patience);
        return Program.Done;
    }

    public static int Remove()
    {
        Stop();
        if (Exists) Control($"delete {SensorHost.Name}");
        Registry.LocalMachine.DeleteSubKeyTree(Listing, false);
        if (!File.Exists(Installed)) return Program.Done;
        if (IsInstalledCopy)
        {
            // Berkas yang sedang berjalan tidak bisa menghapus dirinya; Windows membuangnya saat dinyalakan lagi.
            MoveFileEx(Installed, null, 4);
            MoveFileEx(Folder, null, 4);
            return Program.Done;
        }
        File.Delete(Installed);
        if (!Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
        return Program.Done;
    }

    private static bool IsInstalledCopy => string.Equals(Self, Installed, StringComparison.OrdinalIgnoreCase);

    private static bool Exists
    {
        get { using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + SensorHost.Name); return key is not null; }
    }

    private static void Stop()
    {
        if (!Exists) return;
        using var service = new ServiceController(SensorHost.Name);
        if (service.Status == ServiceControllerStatus.Stopped) return;
        int id = Process.GetProcessesByName(SensorHost.Name).FirstOrDefault(p => p.SessionId == 0)?.Id ?? 0;
        service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, Patience);
        // Berkasnya baru lepas setelah prosesnya benar-benar selesai.
        try { if (id != 0) Process.GetProcessById(id).WaitForExit((int)Patience.TotalMilliseconds); }
        catch (ArgumentException) { }
    }

    private static void Control(string arguments)
    {
        using var run = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true });
        run.WaitForExit();
        if (run.ExitCode != 0) throw new InvalidOperationException("sc.exe: " + run.ExitCode);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool MoveFileEx(string from, string? to, int flags);
}
