using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Lekuk.Windows;

public static class PowerActions
{
    public static void Lock() => LockWorkStation();
    public static void Sleep() => SetSuspendState(false, false, false);
    public static void SignOut() => Run("/l");
    public static void Restart() => Run("/r /t 0");
    public static void ShutDown() => Run("/s /t 0");

    private static void Run(string arguments) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments) { CreateNoWindow = true, UseShellExecute = false })?.Dispose();

    [DllImport("user32.dll")] private static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] private static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);
}
