using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;

namespace Lekuk.Sensor;

/// <summary>Pembaca putaran kipas. Tanpa argumen berjalan sebagai layanan Windows; dengan argumen memasang atau menghapus dirinya.</summary>
public static class Program
{
    // Dipakai juga oleh SensorService di HanzDeck dan oleh penghapus HanzDeck.
    public const string InstallMode = "--pasang", RemoveMode = "--hapus";
    public const int Done = 0, Failed = 1, NoFans = 3, Refused = 1223;

    public static int Main(string[] args)
    {
        string mode = args.Length == 1 ? args[0] : "";
        if (mode != InstallMode && mode != RemoveMode)
        {
            if (!Environment.UserInteractive) ServiceBase.Run(new SensorHost());
            return Done;
        }
        try
        {
            if (!IsAdministrator()) return AskAdministrator(mode);
            return mode == InstallMode ? Setup.Install() : Setup.Remove();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Refused) { return Refused; }
        catch (Exception) { return Failed; }
    }

    private static bool IsAdministrator()
    {
        using var user = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static int AskAdministrator(string mode)
    {
        using var again = Process.Start(new ProcessStartInfo(Setup.Self, mode) { UseShellExecute = true, Verb = "runas" });
        again.WaitForExit();
        return again.ExitCode;
    }
}
